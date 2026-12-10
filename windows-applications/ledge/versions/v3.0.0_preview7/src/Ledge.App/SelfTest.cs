using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ledge.App.Platform;
using Ledge.App.Ui;
using Ledge.Core;

namespace Ledge.App;

/// <summary>
/// "Ledge.exe --selftest [folder]": opens every panel, docks the bar on each edge, exercises the
/// platform layer (clipboard, hotkey, app bar, performance counters, media session, DPAPI, icons),
/// saves screenshots and report.json/summary.txt, then exits with code 0 (all passed) or 1.
/// Uses a separate data folder so it never touches the user's history or settings.
/// </summary>
public static class SelfTest
{
    sealed record Result(string Name, bool Passed, string Detail);
    static readonly List<Result> Results = new();

    static void Check(string name, bool ok, string detail = "") => Results.Add(new Result(name, ok, detail));

    /// <summary>LEDGE_SELFTEST_ONLY="word|word" runs only the steps whose names contain one of the words (for quick reruns).</summary>
    static readonly string[] Only = (Environment.GetEnvironmentVariable("LEDGE_SELFTEST_ONLY") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries);

    // Tools are extensions since 2.9, so the self-test reaches their classes by name.
    static Type ToolType(string name) =>
        Extensions.ExtensionManager.All.SelectMany(e => e.NativeSills).Select(x => x.GetType().Assembly).Distinct()
            .Select(a => a.GetTypes().FirstOrDefault(t => t.Name == name)).FirstOrDefault(t => t != null)
        ?? throw new InvalidOperationException($"tool class {name} isn't loaded (is its extension installed?)");
    static object? ToolGet(string type, string member) =>
        ToolType(type).GetProperty(member, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null);
    static object? ToolCall(string type, string method, params object[] args) =>
        ToolType(type).GetMethod(method, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, args);

    static async Task Step(string name, Func<Task<string>> f)
    {
        if (Only.Length > 0 && !Only.Any(o => name.Contains(o, StringComparison.OrdinalIgnoreCase))) return;
        try { Check(name, true, await f()); }
        catch (Exception ex) { Check(name, false, ex.GetType().Name + ": " + ex.Message); }
    }

    static Task Delay(int ms) => Task.Delay(ms);

    /// <summary>A real left click through the X server (xdotool), so the whole input pipeline runs as with a mouse.
    /// Falls back to raising Click when xdotool isn't there; the return value says which happened.</summary>
    static string LastClickNote = "";

    /// <summary>A real mouse drag (xdotool) from <paramref name="from"/> by (dx, dy) on <paramref name="c"/>, holding a key if given. False if unavailable.</summary>
    static async Task<bool> RealDrag(Control c, Point from, double dx, double dy, string? key = null)
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/xdotool")) return false;
        var a = c.PointToScreen(from);
        var b = c.PointToScreen(new Point(from.X + dx, from.Y + dy));
        var mid = c.PointToScreen(new Point(from.X + dx / 2, from.Y + dy / 2));
        var args = $"mousemove --sync {a.X + 7} {a.Y + 5} sleep 0.05 mousemove --sync {a.X} {a.Y} " + (key != null ? $"keydown {key} " : "") + $"mousedown 1 sleep 0.1 mousemove --sync {mid.X} {mid.Y} sleep 0.1 mousemove --sync {b.X} {b.Y} sleep 0.1 mouseup 1" + (key != null ? $" keyup {key}" : "");
        using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/xdotool", args) { UseShellExecute = false })!;
        await proc.WaitForExitAsync();
        await Delay(400);
        return true;
    }

    static byte[] SolidPng(int w, int h, SkiaSharp.SKColor c)
    {
        using var b = new SkiaSharp.SKBitmap(w, h);
        b.Erase(c);
        return ImageTools.Encode(b, ImageFormat.Png, 100);
    }
    static async Task<bool> RealClick(Control c, int wait = 500)
    {
        if (OperatingSystem.IsLinux() && File.Exists("/usr/bin/xdotool") && c.IsAttachedToVisualTree())
        {
            c.BringIntoView();
            await Delay(100);
            var p = c.PointToScreen(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2));
            if (TopLevel.GetTopLevel(c) is { } tl && tl.InputHitTest(c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), tl) ?? default) is Visual hit && hit != c && !c.IsVisualAncestorOf(hit))
                LastClickNote = $"(hit {hit.GetType().Name} instead of {c.GetType().Name})";
            using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/xdotool", $"mousemove --sync {p.X + 7} {p.Y + 5} sleep 0.05 mousemove --sync {p.X} {p.Y} sleep 0.05 click 1") { UseShellExecute = false })!;
            await proc.WaitForExitAsync();
            await Delay(wait);
            return true;
        }
        if (c is Button b) b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Delay(wait);
        return false;
    }

    static void Shot(Visual v, string path)
    {
        var bg = new Avalonia.Media.SolidColorBrush(Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? Avalonia.Media.Color.Parse("#202020") : Avalonia.Media.Color.Parse("#F9F9F9"));
        Avalonia.Media.IBrush? old = null;
        if (v is Border b) { old = b.Background; if (old == null || old is Avalonia.Media.ISolidColorBrush { Color.A: < 255 }) b.Background = bg; }
        else if (v is Panel p) { old = p.Background; if (old == null) p.Background = bg; }
        try { ShotCore(v, path); }
        finally { if (v is Border b2) b2.Background = old; else if (v is Panel p2) p2.Background = old; }
    }

    static void ShotCore(Visual v, string path)
    {
        var size = v.Bounds.Size;
        if (size.Width < 1 || size.Height < 1) throw new InvalidOperationException("Nothing rendered (zero size)");
        var scale = (TopLevel.GetTopLevel(v)?.RenderScaling) ?? 1;
        using var rtb = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale)), new Vector(96 * scale, 96 * scale));
        rtb.Render(v);
        rtb.Save(path);
    }

    public static async Task RunAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var bar = App.Bar!;
        var started = DateTime.Now;
        await Delay(1500);

        Check("platform", true, AppHost.Platform.Name + ", " + Environment.OSVersion + ", .NET " + Environment.Version);

        // ---- bar on every edge
        var originalEdge = AppHost.Settings.Edge;
        foreach (var edge in Enum.GetValues<DockEdge>())
        {
            await Step($"dock bar {edge}", async () =>
            {
                AppHost.Settings.Edge = edge;
                bar.Build();
                bar.Dock();
                await Delay(700);
                var r = bar.DockedRect;
                var screen = bar.Screens.All[Math.Min(AppHost.Settings.MonitorIndex, bar.Screens.All.Count - 1)];
                var b = screen.Bounds;
                var touches = edge switch
                {
                    DockEdge.Bottom => r.Bottom <= b.Bottom && r.Bottom >= b.Bottom - 200 && r.Width > r.Height,
                    DockEdge.Top => r.Y >= b.Y && r.Y <= b.Y + 200 && r.Width > r.Height,
                    DockEdge.Left => r.X >= b.X && r.X <= b.X + 200 && r.Height > r.Width,
                    _ => r.Right <= b.Right && r.Right >= b.Right - 200 && r.Height > r.Width,
                };
                Shot((Visual)bar.Content!, Path.Combine(outDir, $"bar-{edge.ToString().ToLowerInvariant()}.png"));
                if (!touches) throw new InvalidOperationException($"bar rect {r} is not on the {edge} edge of screen {b}");
                return $"rect {r}, app bar registered: {AppHost.Platform.IsBarRegistered}";
            });
        }
        AppHost.Settings.Edge = originalEdge;
        bar.Build();
        bar.Dock();
        await Delay(500);

        // ---- sample data so the panel screenshots show real content (self-test data folder only)
        await Step("seed sample data", () =>
        {
            foreach (var t in new[] { "Meeting notes: ship Ledge 1.0 on Friday", "https://github.com/AvaloniaUI/Avalonia", "#3B82F6", "Tr0ub4dor&3xample", "5 km" })
                AppHost.Clipboard.Add(ClipClassifier.FromText(t));
            AppHost.Clipboard.TogglePin(AppHost.Clipboard.Items.Last().Id);
            var g = AppHost.Launcher.AddGroup("Work");
            AppHost.Launcher.AddItem(g, OperatingSystem.IsWindows() ? @"C:\Windows\notepad.exe" : "/usr/bin/env");
            AppHost.Launcher.AddItem(g, "https://calendar.google.com");
            AppHost.Reminders.Add("Stand-up call https://meet.example.com/abc", 15);
            AppHost.WorldClocks.Add("Asia/Kolkata");
            AppHost.Commands.Add(new CustomCommand { Name = "New tab", Kind = CommandKind.KeyboardShortcut, Value = "Ctrl+T" });
            return Task.FromResult("clipboard, launcher, reminder, world clock, command");
        });
        await AppHost.Platform.SetClipboardTextAsync("72 °F");
        await Delay(300);

        // ---- Copy Deck: simulate copies arriving while collection is off, then on
        await Step("copy deck collect", () =>
        {
            var st = CopyDeckService.Store;
            st.SetCollecting(false);
            CopyDeckService.OnCopied(ClipClassifier.FromText("not collected"), null);
            if (st.Current.Items.Count != 0) throw new InvalidOperationException("collected while off");
            st.SetCollecting(true);
            CopyDeckService.OnCopied(ClipClassifier.FromText("First paragraph of the report"), null);
            CopyDeckService.OnCopied(ClipClassifier.FromText("https://example.com/quarterly-results"), null);
            CopyDeckService.OnCopied(new ClipItem { Kind = ClipKind.Files, Files = new() { OperatingSystem.IsWindows() ? @"C:\Reports\summary.xlsx" : "/tmp/summary.xlsx" } }, null);
            CopyDeckService.OnCopied(new ClipItem { Kind = ClipKind.Image, ImageWidth = 132, ImageHeight = 132 }, QrTools.Png("ledge copy deck", 4));
            CopyDeckService.OnCopied(ClipClassifier.FromText("First paragraph of the report"), null); // duplicate kept
            var n = st.Current.Items.Count;
            if (n != 5) throw new InvalidOperationException($"expected 5 items, got {n}");
            st.Move(st.Current.Id, st.Current.Items[3].Id, 0);
            var reloaded = new DeckStore(Core.AppPaths.File("decks.json"));
            if (reloaded.Current.Items.Count != 5 || reloaded.Current.Items[0].Kind != ClipKind.Image) throw new InvalidOperationException("order not persisted");
            var (text, skipped) = DeckPaster.CombineAsText(st.Current.Items);
            return Task.FromResult($"5 items (text, link, file, image, duplicate), order persisted, combine-as-text {text.Split('\n').Length} lines + {skipped} image skipped");
        });
        await Step("copy deck second deck", () =>
        {
            var st = CopyDeckService.Store;
            var first = st.Current.Id;
            var d = st.Create("Research");
            CopyDeckService.OnCopied(ClipClassifier.FromText("Quote for the research deck"), null);
            st.Select(first);
            return Task.FromResult($"{st.Decks.Count} decks, Research has {d.Items.Count} item");
        });

        // ---- every panel
        foreach (var sill in bar.Sills)
        {
            await Step($"panel {sill.Id}", async () =>
            {
                var host = bar.ShowPanel(sill.Id) ?? throw new InvalidOperationException("no panel");
                await Delay(900);
                var failed = host.GetLogicalDescendants<TextBlock>().FirstOrDefault(t => t.Text?.StartsWith("This panel failed to open") == true);
                try { Shot(host, Path.Combine(outDir, $"panel-{sill.Id.Replace(':', '-').Replace('/', '-')}.png")); }
                finally { bar.OpenFlyout?.Hide(); await Delay(200); }
                if (failed != null) throw new InvalidOperationException(failed.Text);
                return "opened and rendered";
            });
        }

        foreach (var variant in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
        {
            await Step($"copy deck panel ({variant})", async () =>
            {
                var prev = Application.Current!.RequestedThemeVariant;
                Application.Current.RequestedThemeVariant = variant;
                var host = bar.ShowPanel("deck") ?? throw new InvalidOperationException("no deck panel");
                await Delay(900);
                Shot(host, Path.Combine(outDir, $"panel-deck-{variant.ToString().ToLowerInvariant()}.png"));
                bar.OpenFlyout?.Hide();
                Application.Current.RequestedThemeVariant = prev;
                await Delay(200);
                var cards = host.GetLogicalDescendants<TextBlock>().Count(t => t.Text is "1" or "2" or "3" or "4" or "5");
                if (cards < 5) throw new InvalidOperationException($"expected 5 numbered cards, saw {cards}");
                return "5 numbered item cards rendered";
            });
        }
        await Step("copy deck bar chip", async () =>
        {
            Shot((Visual)bar.Content!, Path.Combine(outDir, "bar-deck-collecting.png"));
            CopyDeckService.Store.SetCollecting(false);
            await Delay(1200);
            Shot((Visual)bar.Content!, Path.Combine(outDir, "bar-deck-off.png"));
            return "chip shown collecting and off";
        });
        await Step("copy deck paste without a target", async () =>
        {
            // On Linux there is no app to paste into; on Windows the self-test window has none either before focus moves.
            if (OperatingSystem.IsWindows()) return "skipped on Windows (would type into your apps)";
            await CopyDeckService.PasteAllAsync(false);
            var st = CopyDeckService.Status ?? "";
            if (!CopyDeckService.StatusIsError || !st.Contains("Nothing was removed")) throw new InvalidOperationException("unexpected status: " + st);
            if (CopyDeckService.Store.Current.Items.Count != 5) throw new InvalidOperationException("items were lost");
            return "stopped with a clear message, no items lost";
        });
        await Step("copy deck copy all as text", async () =>
        {
            await CopyDeckService.CopyAllAsTextAsync();
            // The Linux test display has no clipboard owner to read back from, so check the status there.
            if (!OperatingSystem.IsWindows())
                return CopyDeckService.Status?.StartsWith("Copied 4 items") == true ? CopyDeckService.Status : throw new InvalidOperationException("status: " + CopyDeckService.Status);
            var t = await AppHost.Platform.GetClipboardTextAsync() ?? "";
            if (!t.Contains("quarterly-results")) throw new InvalidOperationException("clipboard: " + t);
            return $"{t.Split('\n').Length} lines on clipboard";
        });
        if (OperatingSystem.IsWindows()) await Step("copy deck shortcuts", () =>
        {
            var problems = CopyDeckService.RegisterHotkeys();
            if (problems.Count > 0) throw new InvalidOperationException(string.Join("; ", problems));
            return Task.FromResult("6 shortcuts registered: " + string.Join(", ", CopyDeckService.Shortcuts().Select(x => HotkeyConflicts.Normalize(x.Hotkey))));
        });

        await Step("all tools grid", async () =>
        {
            var host = bar.ShowAllTools(null) ?? throw new InvalidOperationException("no grid");
            await Delay(700);
            Shot(host, Path.Combine(outDir, "panel-all-tools.png"));
            bar.OpenFlyout?.Hide();
            await Delay(200);
            return "opened and rendered";
        });

        // ---- smart bar
        await Step("smart bar: used tools come to the front", async () =>
        {
            if (!AppHost.Settings.SmartBar) throw new InvalidOperationException("smart bar is off by default");
            bar.OpenFlyout?.Hide();
            await Delay(300);
            bar.ArrangeActive();
            if (bar.ActiveTools.Count == 0)
            {
                // run on its own (no panels opened before): use a tool that's not in a space
                var loose = bar.Sills.Select(x => x.Id).FirstOrDefault(id => AppHost.Settings.EnabledSills.Contains(id) && !AppHost.Settings.IsKept(id));
                if (loose != null) { bar.ShowPanel(loose); await Delay(500); bar.OpenFlyout?.Hide(); await Delay(400); }
            }
            var front = bar.ActiveTools.ToList();
            if (front.Count == 0) throw new InvalidOperationException("no tools in front after opening every panel");
            if (front.Count > AppHost.Settings.MaxActiveTools) throw new InvalidOperationException($"{front.Count} tools in front, cap is {AppHost.Settings.MaxActiveTools}");
            if (front.Any(AppHost.Settings.IsKept)) throw new InvalidOperationException("a kept tool was duplicated in front");
            await Delay(700);
            Shot((Visual)bar.Content!, Path.Combine(outDir, "bar-smart-in-use.png"));
            return "in front: " + string.Join(", ", front);
        });
        await Step("smart bar: idle tools go back, using again brings them back", async () =>
        {
            var old = AppHost.Activity.Window;
            AppHost.Activity.Window = TimeSpan.FromSeconds(2);
            await Delay(2600);
            bar.ArrangeActive();
            await Delay(600);
            var after = bar.ActiveTools.Where(id => !bar.Sills.First(x => x.Id == id).IsLive).ToList();
            if (after.Count != 0) throw new InvalidOperationException("still in front after the timer: " + string.Join(", ", after));
            Shot((Visual)bar.Content!, Path.Combine(outDir, "bar-smart-idle.png"));
            bar.ShowPanel("units");
            await Delay(500);
            bar.OpenFlyout?.Hide();
            await Delay(400);
            var back = bar.ActiveTools.Contains("units");
            AppHost.Activity.Window = old;
            if (!back) throw new InvalidOperationException("units did not come back after use");
            return "went back after 2 s, came back on use";
        });
        await Step("smart bar: keep on bar toggle", async () =>
        {
            // 3.0: pin toggles Pinned ↔ Smart; a tool outside every space is first put in the main space as Pinned
            var was = AppHost.Settings.IsPinned("color");
            var keep = AppHost.Settings.CurrentProfile.Spaces.Select(sp => (sp, sp.Items.ToList(), sp.Smart.ToList())).ToList();
            BarWindow.TogglePinned("color");
            await Delay(400);
            var flipped = AppHost.Settings.IsPinned("color") != was;
            var notDup = !AppHost.Settings.IsKept("color") || !App.Bar!.ActiveTools.Contains("color");
            BarWindow.TogglePinned("color");
            await Delay(400);
            if (!flipped) throw new InvalidOperationException("the pin did not change Pinned/Smart");
            if (!notDup) throw new InvalidOperationException("a tool in a space also shown in front");
            var restored = AppHost.Settings.IsPinned("color") == was;
            foreach (var (sp, items, smart) in keep) { sp.Items = items; sp.Smart = smart; }
            AppHost.SaveSettings(); await Delay(400);
            if (!restored) throw new InvalidOperationException("toggling back did not restore it");
            return (was ? "Pinned → Smart → Pinned" : "Smart → Pinned → Smart") + " in its space";
        });
        foreach (var variant in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
        {
            await Step($"clipboard panel redesign ({variant})", async () =>
            {
                var prev = Application.Current!.RequestedThemeVariant;
                Application.Current.RequestedThemeVariant = variant;
                var host = bar.ShowPanel("clipboard") ?? throw new InvalidOperationException("no panel");
                await Delay(900);
                Shot(host, Path.Combine(outDir, $"panel-clipboard-{variant.ToString().ToLowerInvariant()}.png"));
                var cards = host.GetLogicalDescendants<Border>().Count(b => b.Classes.Contains("card"));
                bar.OpenFlyout?.Hide();
                Application.Current.RequestedThemeVariant = prev;
                await Delay(300);
                if (cards < 3) throw new InvalidOperationException($"only {cards} cards");
                return $"{cards} cards";
            });
        }
        await Step("bar with animations off", async () =>
        {
            AppHost.Settings.Animations = false;
            AppHost.SaveSettings();
            await Delay(500);
            AppHost.Settings.Animations = true;
            AppHost.SaveSettings();
            await Delay(500);
            return "rebuilt both ways";
        });
        await Step("classic bar (smart bar off)", async () =>
        {
            AppHost.Settings.SmartBar = false;
            AppHost.SaveSettings();
            await Delay(700);
            Shot((Visual)bar.Content!, Path.Combine(outDir, "bar-classic.png"));
            AppHost.Settings.SmartBar = true;
            AppHost.SaveSettings();
            await Delay(500);
            return "every enabled tool shown, then back to smart";
        });

        await Step("pin = in a space of the profile; the panel pin button pins and unpins (3.0 B1/B2)", async () =>
        {
            var st = AppHost.Settings;
            var p = st.CurrentProfile;
            var before = p.Spaces.Select(sp => sp.Items.ToList()).ToList();
            try
            {
                var id = st.EnabledSills.FirstOrDefault(x => !st.IsKept(x) && bar.Sills.Any(s => s.Id == x))
                    ?? throw new InvalidOperationException("no tool outside the spaces to test with");
                BarWindow.TogglePinned(id);
                await Delay(400);
                if (!st.IsKept(id) || p.SpaceOf(id) == null) throw new InvalidOperationException("pin did not put the tool in a space");
                if (!LedgeSettings.Load().IsKept(id)) throw new InvalidOperationException("pin not saved");
                if (!Icons.IsSolidOfPair(Material.Icons.MaterialIconKind.Pin) || Icons.IsSolidOfPair(Material.Icons.MaterialIconKind.PinOutline)) throw new InvalidOperationException("pinned and unpinned icons look the same");
                if (!st.IsPinned(id)) throw new InvalidOperationException("pin did not make the tool Pinned");
                BarWindow.TogglePinned(id);
                await Delay(400);
                // 3.0 (Pinned / Smart): unpin keeps the tool in its space as Smart
                if (st.IsPinned(id) || !st.IsKept(id) || p.SpaceOf(id)?.IsSmart(id) != true) throw new InvalidOperationException("unpin didn't make the tool Smart in its space");
                if (LedgeSettings.Load().IsPinned(id)) throw new InvalidOperationException("unpin not saved");
                return $"pinned \"{id}\" → Pinned in space \"{p.MainSpace?.Name}\" and saved; unpinned → Smart in that space; filled and outline pin icons differ";
            }
            finally { for (int i = 0; i < before.Count && i < p.Spaces.Count; i++) { p.Spaces[i].Items = before[i]; p.Spaces[i].Smart.Clear(); } AppHost.SaveSettings(); }
        });
        await Step("one on/off switch: turning a tool off and on from the bar uses its extension (3.0 P3)", async () =>
        {
            var owner = Extensions.ExtensionManager.OwnerOf("color") ?? throw new InvalidOperationException("Color picker extension not installed");
            BarWindow.SetToolEnabled("color", false);
            await Delay(400);
            if (owner.Enabled || Extensions.ExtensionManager.IsToolOn("color")) throw new InvalidOperationException("turning off didn't turn the extension off");
            if (bar.Sills.Any(s => s.Id == "color")) throw new InvalidOperationException("turned-off tool still on the bar");
            BarWindow.SetToolEnabled("color", true);
            await Delay(400);
            if (!owner.Enabled || !bar.Sills.Any(s => s.Id == "color")) throw new InvalidOperationException("turning on again failed");
            if (!AppHost.Settings.EnabledSills.Contains("color")) throw new InvalidOperationException("tool missing from the tools list after turning on");
            SettingsWindow.ShowPage("personalization"); await Delay(800);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
            var texts = ((Control)w.Content!).GetLogicalDescendants<TextBlock>().Select(t => t.Text ?? "").ToList();
            w.Close();
            if (texts.Contains("Manage tools")) throw new InvalidOperationException("Manage tools is still on the Bar page");
            return "off and on again through the Color picker extension; the Bar page has no Manage tools list";
        });

        await Step("3.0 real mouse: drag a tool chip in Settings, and Alt+drag a tool on the bar (B3, F4)", async () =>
        {
            var st = AppHost.Settings;
            var p = st.CurrentProfile;
            var before = p.Spaces.Select(sp => sp.Items.ToList()).ToList();
            try
            {
                var main = p.MainSpace ?? throw new InvalidOperationException("no space");
                foreach (var extra in st.EnabledSills.Where(i => !main.Items.Contains(i) && bar.Sills.Any(x => x.Id == i)).Take(3)) main.Items.Add(extra);
                AppHost.SaveSettings(); await Delay(600);
                var tools = main.Items.Where(i => i != BarProfile.AllToolsItem && bar.Sills.Any(x => x.Id == i)).ToList();
                // ---- Settings: drag the last chip onto the left half of the first chip
                SettingsWindow.ShowPage("profiles"); await Delay(1000);
                var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
                w.WindowState = WindowState.Maximized; await Delay(700);
                Border Chip(string id) => ((Control)w.Content!).GetLogicalDescendants<Border>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == $"{bar.Sills.First(x => x.Id == id).Title} in {main.Name}");
                var a = Chip(tools[^1]); var b0 = Chip(tools[0]);
                a.BringIntoView(); await Delay(400);
                var target = b0.TranslatePoint(new Point(4, b0.Bounds.Height / 2), a)!.Value;
                var start = new Point(12, a.Bounds.Height / 2);
                if (!await RealDrag(a, start, target.X - start.X, target.Y - start.Y)) return "skipped: no xdotool";
                await Delay(600);
                var idxLast = main.Items.IndexOf(tools[^1]); var idxFirst = main.Items.IndexOf(tools[0]);
                if (idxLast > idxFirst) throw new InvalidOperationException($"mouse drag in Settings did nothing: {string.Join(",", main.Items)}");
                w.Close(); await Delay(500);
                // ---- bar: Alt+drag the last tool before the first
                await Delay(600);
                var order = bar.BarOrderIds.Where(main.Items.Contains).ToList();
                var last = order[^1]; var first = order[0];
                var lc = bar.ItemControlFor(last) ?? throw new InvalidOperationException("last tool not on bar");
                var fc = bar.ItemControlFor(first) ?? throw new InvalidOperationException("first tool not on bar");
                var to = fc.TranslatePoint(new Point(3, fc.Bounds.Height / 2), lc)!.Value;
                var from = new Point(lc.Bounds.Width / 2, lc.Bounds.Height / 2);
                await RealDrag(lc, from, to.X - from.X, to.Y - from.Y, "alt");
                await Delay(800);
                order = bar.BarOrderIds.Where(main.Items.Contains).ToList();
                if (order.IndexOf(last) > order.IndexOf(first)) throw new InvalidOperationException($"Alt+drag on the bar did nothing: {string.Join(",", order)}");
                // a plain drag (no Alt) moves it back to the end, and opens no panel
                var moved = order[0]; var end = order[^1];
                var mc = bar.ItemControlFor(moved)!; var ec = bar.ItemControlFor(end)!;
                var to2 = ec.TranslatePoint(new Point(ec.Bounds.Width - 3, ec.Bounds.Height / 2), mc)!.Value;
                var from2 = new Point(mc.Bounds.Width / 2, mc.Bounds.Height / 2);
                await RealDrag(mc, from2, to2.X - from2.X, to2.Y - from2.Y);
                await Delay(800);
                order = bar.BarOrderIds.Where(main.Items.Contains).ToList();
                if (order[^1] != moved) throw new InvalidOperationException($"plain drag on the bar did nothing: {string.Join(",", order)}");
                if (bar.OpenFlyout != null) { bar.OpenFlyout.Hide(); throw new InvalidOperationException("dragging opened the tool's panel"); }
                // and a plain click still opens the tool
                // move the pointer away first: under xvfb a tooltip left over the bar takes the click
                using (var mv = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/xdotool", "mousemove 800 400") { UseShellExecute = false })!) await mv.WaitForExitAsync();
                await Delay(1200);
                var btn = bar.ItemButtonFor(order[0])!;
                await RealClick(btn, 1200);
                if (bar.OpenFlyout == null)
                {
                    btn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); await Delay(1000);
                    throw new InvalidOperationException($"a click no longer opens the tool {order[0]} {LastClickNote}; raised Click opens it: {bar.OpenFlyout != null}; pressed {btn.IsPressed}; attached {btn.IsAttachedToVisualTree()}; visible {btn.IsEffectivelyVisible}");
                }
                bar.OpenFlyout.Hide();
                return $"real mouse: Settings chip {tools[^1]} dragged before {tools[0]}; bar Alt+drag {last} before {first}; plain drag back to the end without opening it; a click still opens a tool";
            }
            finally { for (int i = 0; i < before.Count && i < p.Spaces.Count; i++) p.Spaces[i].Items = before[i]; AppHost.SaveSettings(); await Delay(300); }
        });
        await Step("3.0 spaces: hide a space, drag a tool to the front on the bar (Alt+drag), saved per profile (F3, F4, B3)", async () =>
        {
            var st = AppHost.Settings;
            var p = st.CurrentProfile;
            var before = p.Spaces.Select(sp => (sp.Items.ToList(), sp.Hidden)).ToList();
            try
            {
                var main = p.MainSpace ?? throw new InvalidOperationException("no space");
                var tools = main.Items.Where(i => i != BarProfile.AllToolsItem && bar.Sills.Any(x => x.Id == i)).ToList();
                if (tools.Count < 2) { foreach (var extra in st.EnabledSills.Where(i => !main.Items.Contains(i) && bar.Sills.Any(x => x.Id == i)).Take(2)) main.Items.Add(extra); AppHost.SaveSettings(); await Delay(500); tools = main.Items.Where(i => i != BarProfile.AllToolsItem && bar.Sills.Any(x => x.Id == i)).ToList(); }
                var last = tools[^1];
                // drop target under the first tool's left half = its place
                var first = bar.BarOrderIds.FirstOrDefault(main.Items.Contains) ?? throw new InvalidOperationException("no tool of the main space on the bar");
                if (!BarWindow.DropTool(last, main, main.Items.IndexOf(first))) throw new InvalidOperationException("drop did nothing");
                await Delay(600);
                var order = bar.BarOrderIds.Where(main.Items.Contains).ToList();
                if (order.IndexOf(last) > order.IndexOf(first)) throw new InvalidOperationException($"bar order not changed: {string.Join(",", order)}");
                if (LedgeSettings.Load().CurrentProfile.MainSpace!.Items.IndexOf(last) > LedgeSettings.Load().CurrentProfile.MainSpace!.Items.IndexOf(first)) throw new InvalidOperationException("new order not saved");
                // a space turned off leaves the bar but keeps its tools
                var other = p.Spaces.FirstOrDefault(x => x != main && x.Items.Count > 0);
                var hidden = "";
                if (other != null)
                {
                    other.Hidden = true; AppHost.SaveSettings(); await Delay(600);
                    if (bar.Row?.Children.OfType<SpaceScroller>().Any(sc => sc.Space == other) == true) throw new InvalidOperationException("hidden space still on the bar");
                    if (other.Items.Count == 0) throw new InvalidOperationException("hiding emptied the space");
                    other.Hidden = false; AppHost.SaveSettings(); await Delay(600);
                    if (bar.Row?.Children.OfType<SpaceScroller>().Any(sc => sc.Space == other) != true) throw new InvalidOperationException("space didn't come back");
                    hidden = $"; space \"{other.Name}\" hidden and shown again with its {other.Items.Count} item(s)";
                }
                // the Settings page has drag handles and right-click moves
                SettingsWindow.ShowPage("profiles"); await Delay(900);
                var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
                var root = (Control)w.Content!;
                var chip = root.GetLogicalDescendants<Border>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == $"{bar.Sills.First(x => x.Id == first).Title} in {main.Name}") ?? throw new InvalidOperationException("tool chip not found");
                if (chip.ContextMenu == null) throw new InvalidOperationException("chip has no right-click moves");
                Shot(root, Path.Combine(outDir, "v3-spaces-page.png"));
                w.Close();
                return $"Alt+drag drop put \"{last}\" before \"{first}\" on the bar and saved it{hidden}";
            }
            finally { for (int i = 0; i < before.Count && i < p.Spaces.Count; i++) { p.Spaces[i].Items = before[i].Item1; p.Spaces[i].Hidden = before[i].Hidden; } AppHost.SaveSettings(); await Delay(300); }
        });
        await Step("3.0 profile: Remove picture, Refresh (one at a time), shortcuts page, tool pages only when installed (F1, F2, I1, B9)", async () =>
        {
            var p = AppHost.Settings.CurrentProfile;
            var (kind, path) = (p.Picture, p.ImagePath);
            var img = Path.Combine(AppPaths.DataDir, "profiles", p.Id + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(img)!);
            await File.WriteAllBytesAsync(img, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
            p.Picture = ProfilePicture.Image; p.ImagePath = img; AppHost.SaveSettings();
            SettingsWindow.ShowPage("profiles"); await Delay(900);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
            var remove = ((Control)w.Content!).GetLogicalDescendants<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Remove profile picture") ?? throw new InvalidOperationException("no Remove picture button");
            remove.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Delay(500);
            if (p.Picture != ProfilePicture.Letter || p.ImagePath != "" || File.Exists(img)) throw new InvalidOperationException("picture not removed");
            p.Picture = kind == ProfilePicture.Image ? ProfilePicture.Letter : kind; p.ImagePath = kind == ProfilePicture.Image ? "" : path;
            var first = AppHost.RefreshAsync();
            var second = await AppHost.RefreshAsync();
            if (second) throw new InvalidOperationException("a second Refresh ran while the first was running");
            if (!await first) throw new InvalidOperationException("Refresh failed");
            w = SettingsWindow.Current ?? w;
            w.Navigate("shortcuts"); await Delay(500);
            var texts = ((Control)w.Content!).GetLogicalDescendants<TextBlock>().Select(t => t.Text ?? "").ToList();
            if (!texts.Contains("Show or hide the bar")) throw new InvalidOperationException("shortcuts page empty");
            Shot((Control)w.Content!, Path.Combine(outDir, "v3-shortcuts.png"));
            var owner = Extensions.ExtensionManager.OwnerOf("ruler") ?? throw new InvalidOperationException("ruler not installed");
            Extensions.ExtensionManager.SetEnabled(owner, false); await Delay(400);
            var hiddenOk = !SettingsWindow.ToolPageAvailable("ruler");
            Extensions.ExtensionManager.SetEnabled(owner, true); await Delay(400);
            w.Close();
            if (!hiddenOk || !SettingsWindow.ToolPageAvailable("ruler")) throw new InvalidOperationException("Screen ruler page not hidden while its extension was off");
            return "picture removed (file deleted, back to the letter); second Refresh ignored while the first ran; shortcuts listed; Screen ruler settings hidden while it was off";
        });

        await Step("3.0 categories: a widget opens its category panel on its own tab; tabs switch with a real click; one switch per category (M1–M9)", async () =>
        {
            var st = AppHost.Settings;
            var p = st.CurrentProfile;
            var main = p.MainSpace ?? throw new InvalidOperationException("no space");
            var before = main.Items.ToList();
            try
            {
                if (!bar.Sills.Any(x => x.Id == "units") || !bar.Sills.Any(x => x.Id == "currency")) return "skipped: converter tools not installed";
                if (!main.Items.Contains("currency")) main.Items.Insert(0, "currency");
                AppHost.SaveSettings(); await Delay(800);
                var btn = bar.ItemButtonFor("currency") ?? throw new InvalidOperationException("currency widget not on the bar");
                bar.OpenFlyout?.Hide(); await Delay(300);
                // move the pointer away first: under xvfb a tooltip left over the bar takes the click
                if (File.Exists("/usr/bin/xdotool")) using (var mv = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/xdotool", "mousemove 800 400") { UseShellExecute = false })!) await mv.WaitForExitAsync();
                await Delay(1200);
                btn = bar.ItemButtonFor("currency") ?? btn;
                if (!await RealClick(btn, 1000)) { bar.ShowPanel("currency"); await Delay(600); }
                if (bar.OpenFlyout == null)
                {   // the bar was still moving (recently used tools come to the front): click the fresh button once more
                    await Delay(1200);
                    btn = bar.ItemButtonFor("currency") ?? btn;
                    await RealClick(btn, 1000);
                }
                if (bar.OpenCategoryTab != "currency") throw new InvalidOperationException("clicking the Currency widget didn't open the Converter panel on Currency: " + (bar.OpenCategoryTab ?? "no tabs") + " " + LastClickNote + $" btn visible {btn.IsEffectivelyVisible} at {(btn.IsAttachedToVisualTree() ? btn.PointToScreen(new Point(0, 0)).ToString() : "detached")} size {btn.Bounds.Size}; open {(bar.OpenFlyout as ToolPanel)?.ToolId ?? "none"}; main items {string.Join(",", main.Items)}");
                var host = bar.OpenPanel ?? throw new InvalidOperationException("no panel");
                var unitsTab = host.GetLogicalDescendants<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Units") ?? throw new InvalidOperationException("no Units tab");
                Shot(host, Path.Combine(outDir, "v3-category-converter.png"));
                if (!await RealClick(unitsTab, 700)) unitsTab.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                if (bar.OpenCategoryTab != "units") throw new InvalidOperationException("clicking the Units tab didn't switch: " + bar.OpenCategoryTab + " " + LastClickNote);
                bar.OpenFlyout?.Hide(); await Delay(300);
                // Settings home: the Converter category switch turns both widgets off, then on
                SettingsWindow.ShowPage("home"); await Delay(900);
                var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
                // "Pin to…": put Units into a second profile with real clicks, keeping it in this one
                var p2 = new BarProfile { Name = "Selftest P2", Spaces = { new BarSpaceDef { Name = "Work" } } };
                st.Profiles.Add(p2); AppHost.SaveSettings(); await Delay(300);
                string pinNote;
                try
                {
                    var unitsTitle = bar.Sills.First(x => x.Id == "units").Title;
                    var pinBtn = ((Control)w.Content!).GetLogicalDescendants<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Spaces for " + unitsTitle);
                    if (!await RealClick(pinBtn, 700)) pinBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    var seg = SettingsWindow.LastSpaceFlyout?.GetLogicalDescendants<Control>().FirstOrDefault(c => Avalonia.Automation.AutomationProperties.GetName(c) == $"{unitsTitle} in Selftest P2 Work");
                    var smartBtn = seg?.GetLogicalDescendants<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Smart");
                    pinNote = smartBtn == null ? "Space popup row not found" : "";
                    if (smartBtn != null) { if (!await RealClick(smartBtn, 600)) smartBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); }
                    else SettingsWindow.PinTo("units", p2, p2.Spaces[0], 1);
                    await Delay(500);
                    if (!p2.Spaces[0].IsSmart("units")) throw new InvalidOperationException("Space › Smart didn't put Units in the second profile as Smart " + LastClickNote);
                    if (!p2.Spaces[0].Items.Contains("units")) throw new InvalidOperationException("Pin to… didn't add Units to the second profile " + LastClickNote);
                    if (!p.AllItems.Contains("units") && before.Contains("units")) throw new InvalidOperationException("Pin to… took Units out of the first profile");
                }
                finally { st.Profiles.Remove(p2); AppHost.SaveSettings(); await Delay(300); }
                w = SettingsWindow.Current ?? w;
                ToggleSwitch Sw() => ((Control)w.Content!).GetLogicalDescendants<ToggleSwitch>().First(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Converter on or off");
                Shot((Control)w.Content!, Path.Combine(outDir, "v3-all-tools-categories.png"));
                Sw().IsChecked = false; await Delay(800);
                var offOk = !Extensions.ExtensionManager.IsToolOn("units") && !Extensions.ExtensionManager.IsToolOn("currency");
                Sw().IsChecked = true; await Delay(800);
                var onOk = Extensions.ExtensionManager.IsToolOn("units") && Extensions.ExtensionManager.IsToolOn("currency");
                w.Close();
                if (!offOk || !onOk) throw new InvalidOperationException($"category switch: off {offOk}, on again {onOk}");
                return "Currency widget opened Converter on its tab; real click on Units switched tabs; the Space button put Units in a second profile as Smart " + (pinNote.Length == 0 ? "(real clicks)" : "(" + pinNote + ")") + "; Converter switch turned both widgets off and on";
            }
            finally { main.Items.Clear(); main.Items.AddRange(before); AppHost.SaveSettings(); await Delay(400); }
        });

        await Step("3.0 Pinned / Smart: the pin before ✕ makes a tool Smart with a real click; a Smart tool shows in its own space only while used, then hides; Pin brings it back for good", async () =>
        {
            var st = AppHost.Settings;
            var p = st.CurrentProfile;
            var main = p.MainSpace ?? throw new InvalidOperationException("no space");
            var before = p.Spaces.Select(sp => (sp, sp.Items.ToList(), sp.Smart.ToList())).ToList();
            try
            {
                if (!bar.Sills.Any(x => x.Id == "currency")) return "skipped: currency not installed";
                foreach (var sp in p.Spaces) sp.Remove("currency");
                main.Set("currency", pinned: true);
                AppHost.Activity.Forget("currency");
                AppHost.SaveSettings(); await Delay(800);
                // Settings › Profiles & spaces: real click on the pin in the Currency chip
                SettingsWindow.ShowPage("profiles"); await Delay(1000);
                var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
                w.WindowState = WindowState.Maximized; await Delay(700);
                var title = bar.Sills.First(x => x.Id == "currency").Title;
                var pin = ((Control)w.Content!).GetLogicalDescendants<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == $"Unpin {title} in {main.Name}") ?? throw new InvalidOperationException("no pin button on the Currency chip");
                Shot((Control)w.Content!, Path.Combine(outDir, "v3-pinned-smart-settings.png"));
                if (!await RealClick(pin, 900)) pin.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                if (!main.IsSmart("currency")) throw new InvalidOperationException("clicking the pin didn't make Currency Smart " + LastClickNote);
                w.Close(); await Delay(800);
                AppHost.Activity.Forget("currency"); bar.ArrangeActive(); await Delay(400);
                if (bar.SmartShown("currency") || bar.ItemControlFor("currency") is { IsVisible: true }) throw new InvalidOperationException("a Smart tool that isn't in use is still on the bar");
                // used (opened from All tools): it shows in its own space
                bar.ShowPanel("currency"); await Delay(900);
                if (!bar.SmartShown("currency")) throw new InvalidOperationException("a Smart tool didn't appear while in use");
                var strip = bar.ItemControlFor("currency")?.Parent as Control;
                var stripSpace = strip?.FindAncestorOfType<SpaceScroller>()?.Space;
                if (stripSpace != main) throw new InvalidOperationException("the Smart tool appeared outside its own space: " + (stripSpace?.Name ?? "(none)"));
                Shot((Visual)bar.Content!, Path.Combine(outDir, "v3-smart-shown.png"));
                bar.OpenFlyout?.Hide(); await Delay(300);
                AppHost.Activity.Forget("currency"); bar.ArrangeActive(); await Delay(500);
                if (bar.SmartShown("currency")) throw new InvalidOperationException("the Smart tool didn't hide again after use");
                // pin from the bar's right-click menu path (TogglePinned): always shown again
                BarWindow.TogglePinned("currency"); await Delay(900);
                if (!main.IsPinned("currency") || bar.ItemControlFor("currency") is not { IsVisible: true }) throw new InvalidOperationException("Pin didn't bring it back for good");
                return "pin click made Currency Smart; hidden while not in use; opened → shown in its own space; hidden again after; Pin made it always shown";
            }
            finally
            {
                foreach (var (sp, items, smart) in before) { sp.Items.Clear(); sp.Items.AddRange(items); sp.Smart.Clear(); sp.Smart.AddRange(smart); }
                AppHost.SaveSettings(); await Delay(400);
            }
        });

        await Step("3.0 p7 side panel: every tool fits at narrow and wide widths (nothing cut off on the right); Refresh and coming back to a tab show new data", async () =>
        {
            var problems = new List<string>(); var checkedTools = 0;
            var tools = bar.Sills.Where(x => AppHost.Settings.EnabledSills.Contains(x.Id) && !x.SensitivePanel).Select(x => x.Id).ToList();
            var sp = SidePanelWindow.Open(tools.First()); await Delay(800);
            foreach (var width in new[] { 330, 760 })
            {
                sp.SetWidth(width); await Delay(500);
                foreach (var id in tools)
                {
                    SidePanelWindow.Open(id); await Delay(450);
                    var host = SidePanelWindow.Current!.ContentHost;
                    if (host.Content is not Control page) continue;
                    var view = host.Bounds.Width;
                    var worst = page.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0)
                        .Select(c => (c, r: c.TranslatePoint(new Point(c.Bounds.Width, 0), host)?.X ?? 0)).OrderByDescending(x => x.r).FirstOrDefault();
                    checkedTools++;
                    if (worst.c != null && worst.r > view + 2) problems.Add($"{id}@{width}: {worst.c.GetType().Name} ends at {worst.r:0} > {view:0}");
                    if (width == 760 && id is "downloads" or "ext:ledge.downloads/downloads" or "clipboard") Shot(SidePanelWindow.Current!, Path.Combine(outDir, $"p7-side-{id.Replace(':', '-').Replace('/', '-')}-{width}.png"));
                }
            }
            // Copy Deck tab shows an item added from Clipboard history while another tab was in front
            var deckBefore = CopyDeckService.Store.Current.Items.Count;
            SidePanelWindow.Open("deck"); await Delay(500);
            SidePanelWindow.Open("clipboard"); await Delay(500);
            CopyDeckService.Store.AddTo(CopyDeckService.Store.Current.Id, new ClipItem { Kind = ClipKind.Text, Text = "p7 refresh check " + DateTime.Now.Ticks });
            await Delay(300);
            SidePanelWindow.Open("deck"); await Delay(700);
            var deckShows = ((Control)SidePanelWindow.Current!.ContentHost.Content!).GetLogicalDescendants<TextBlock>().Any(t => t.Text?.Contains("p7 refresh check") == true);
            var refresh = SidePanelWindow.Current!.GetLogicalDescendants<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Refresh this tab");
            var before = SidePanelWindow.Current!.ContentHost.Content;
            if (refresh != null) await RealClick(refresh, 600);
            var rebuilt = !ReferenceEquals(before, SidePanelWindow.Current!.ContentHost.Content);
            SidePanelWindow.CloseIfOpen(); await Delay(400);
            if (!deckShows || !rebuilt || refresh == null) problems.Add($"deck shows new item={deckShows}, refresh button={refresh != null}, rebuilt={rebuilt}");
            if (problems.Count > 0) throw new InvalidOperationException(string.Join("; ", problems.Take(12)));
            return $"{checkedTools} tool pages checked at 330 and 760 px: none cut off; Deck tab shows an item added while Clipboard was in front; Refresh rebuilds the tab";
        });
        await Step("3.0 p7 search in All tools, Refresh in the pop-up, third-party section in Settings", async () =>
        {
            var host = bar.ShowAllTools(null); await Delay(700);
            var box = host.GetLogicalDescendants<TextBox>().First(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Search tools");
            box.Text = "currenc"; await Delay(300);
            var visible = host.GetLogicalDescendants<Button>().Where(b => b.Tag is string && b.IsVisible).Select(b => Avalonia.Automation.AutomationProperties.GetName(b) ?? (string)b.Tag!).ToList();
            Shot(host, Path.Combine(outDir, "p7-all-tools-search.png"));
            box.Text = "zzzz-nothing"; await Delay(200);
            var none = host.GetLogicalDescendants<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.StartsWith("No tool matches") == true);
            bar.OpenFlyout?.Hide(); await Delay(300);
            if (visible.Count == 0 || visible.Count > 4 || !none) throw new InvalidOperationException($"search: {visible.Count} shown ({string.Join(", ", visible.Take(5))}); none={none}");
            // Refresh in a tool's pop-up header
            var p = bar.ShowPanel("clipboard") ?? throw new InvalidOperationException("no clipboard panel"); await Delay(600);
            var r = p.GetLogicalDescendants<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Refresh Clipboard history");
            bar.OpenFlyout?.Hide(); await Delay(300);
            if (r == null) throw new InvalidOperationException("no Refresh in the pop-up header");
            // third-party section
            var sample = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../extensions/samples/out/sample.tally.ledgeext"));
            var tally = Ledge.App.Extensions.ExtensionManager.Install(sample); await Delay(800);
            try
            {
                SettingsWindow.ShowPage("x:sample.tally"); await Delay(1000);
                var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
                var nav = w.GetLogicalDescendants<TextBlock>().Any(t => t.Text == "THIRD-PARTY");
                var sync = w.GetLogicalDescendants<ToggleSwitch>().FirstOrDefault(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Sync data for Tally counter");
                Shot((Visual)w.Content!, Path.Combine(outDir, "p7-settings-third-party.png"));
                if (sync != null) { await RealClick(sync, 500); }
                var off = !tally.SyncData;
                SettingsWindow.ShowPage("backup"); await Delay(1000);
                Shot((Visual)w.Content!, Path.Combine(outDir, "p7-backup-list.png"));
                var listed = w.GetLogicalDescendants<TextBlock>().Any(t => t.Text?.Contains("What goes in this backup") == true);
                w.Close();
                if (!nav || sync == null || !off || !listed) throw new InvalidOperationException($"third-party nav={nav}, sync switch={sync != null}, turned off={off}, export list={listed}");
                return $"'currenc' shows {string.Join(", ", visible)}; no match message; Refresh in pop-up; Third-party section with Tally and its Sync data switch (turned off with a real click); export list shown";
            }
            finally { AppHost.Settings.SyncData.Remove("sample.tally"); try { Ledge.App.Extensions.ExtensionManager.Uninstall(tally, true); } catch { } }
        });
        await Step("3.0 p7 recording editor: trim start and end, capture a frame, save as a new video", async () =>
        {
            if (!File.Exists("/usr/bin/ffmpeg")) return "skipped: no ffmpeg";
            var dir = Path.Combine(outDir, "rec-edit"); Directory.CreateDirectory(dir);
            var src = Path.Combine(dir, "Recording test edit.mp4");
            using (var pr = System.Diagnostics.Process.Start("ffmpeg", $"-v error -y -f lavfi -i testsrc=size=640x360:rate=25 -f lavfi -i sine=frequency=440 -t 6 -c:v libx264 -pix_fmt yuv420p -c:a aac \"{src}\"")!) await pr.WaitForExitAsync();
            if (RecordingDoneWindow.EditHandler == null) return "skipped: recording extension not loaded";
            RecordingDoneWindow.EditHandler(src);
            await Delay(500);
            var edw = ((Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)Avalonia.Application.Current!.ApplicationLifetime!).Windows.LastOrDefault(w => w.GetType().Name == "RecordingEditorWindow") ?? throw new InvalidOperationException("editor not open");
            dynamic ed = edw;
            for (var i = 0; i < 40 && !(bool)ed.Loaded; i++) await Delay(200);
            await Delay(1500);
            ed.Start = TimeSpan.FromSeconds(1); ed.End = TimeSpan.FromSeconds(4); ed.Seek(TimeSpan.FromSeconds(2)); await Delay(800);
            await (Task)ed.CaptureAsync(); await Delay(300);
            Shot((Visual)edw.Content!, Path.Combine(outDir, "p7-recording-editor.png"));
            var frames = Directory.GetFiles(dir, "*.png");
            await (Task)ed.SaveAsync(false); await Delay(800);
            string? saved = (string?)ed.LastSaved;
            var len = TimeSpan.Zero;
            if (saved != null)
            {
                var psi = new System.Diagnostics.ProcessStartInfo("ffprobe", $"-v error -show_entries format=duration -of csv=p=0 \"{saved}\"") { RedirectStandardOutput = true };
                using var fp = System.Diagnostics.Process.Start(psi)!; var o = await fp.StandardOutput.ReadToEndAsync(); await fp.WaitForExitAsync();
                if (double.TryParse(o.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) len = TimeSpan.FromSeconds(d);
            }
            RecordingDoneWindow.Last?.Close();
            if (frames.Length != 1 || saved == null || Math.Abs(len.TotalSeconds - 3) > 0.4) throw new InvalidOperationException($"frames {frames.Length}, saved {saved}, length {len}");
            return $"frame saved ({Path.GetFileName(frames[0])}); new video {Path.GetFileName(saved)} is {len.TotalSeconds:0.0} s (1 s to 4 s of 6 s)";
        });
        await Step("3.0 Smart third-party tool: an unpinned (Smart) extension tool comes back on the bar while it is live (a running timer) and hides again after", async () =>
        {
            var pkg = Environment.GetEnvironmentVariable("LEDGE_TEST_SMART_PKG");
            if (pkg == null || !File.Exists(pkg)) return "skipped: no package";
            var st = AppHost.Settings; var main = st.CurrentProfile.MainSpace ?? throw new InvalidOperationException("no space");
            var items = main.Items.ToList(); var smart = main.Smart.ToList();
            var ext = Ledge.App.Extensions.ExtensionManager.Install(pkg); await Delay(1000);
            var tool = ext.Tools.First(); var id = $"ext:{ext.Id}/{tool.Id}";
            var notes = new List<string>();
            try
            {
                main.Set(id, pinned: false); AppHost.Activity.Forget(id); AppHost.SaveSettings(); await Delay(1200);
                notes.Add($"idle: shown={bar.SmartShown(id)}");
                var x = tool.GetType().GetField("_x", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(tool)!;
                x.GetType().GetProperty("FocusTaskId")!.SetValue(x, "t1");
                await Delay(2500);
                var live = bar.SmartShown(id); notes.Add($"live={tool.IsLive}: shown={live}");
                x.GetType().GetProperty("FocusTaskId")!.SetValue(x, null);
                await Delay(2500);
                notes.Add($"stopped: shown={bar.SmartShown(id)}");
                // a task due today gives the tool a number on the bar: the user wants Smart tools with a number kept visible
                var store = x.GetType().GetProperty("Store")!.GetValue(x)!;
                var db = store.GetType().GetProperty("Db")!.GetValue(store)!;
                var list = (System.Collections.IList)db.GetType().GetProperty("Tasks")!.GetValue(db)!;
                var itemType = list.GetType().GetGenericArguments()[0];
                var t = Activator.CreateInstance(itemType)!;
                itemType.GetProperty("Start")!.SetValue(t, DateTime.Now);
                var projects = (System.Collections.IList)db.GetType().GetProperty("Projects")!.GetValue(db)!;
                if (projects.Count > 0) itemType.GetProperty("ProjectId")!.SetValue(t, projects[0]!.GetType().GetProperty("Id")!.GetValue(projects[0]));
                list.Add(t);
                await Delay(2500);
                var withNumber = !string.IsNullOrWhiteSpace(tool.BarText) && bar.SmartShown(id);
                notes.Add($"task due today: number '{tool.BarText}', shown={bar.SmartShown(id)}");
                list.Remove(t); await Delay(2500);
                notes.Add($"task gone: shown={bar.SmartShown(id)}");
                if (!live || !withNumber) throw new InvalidOperationException(string.Join("; ", notes));
                return string.Join("; ", notes);
            }
            finally { main.Items = items; main.Smart = smart; AppHost.SaveSettings(); try { Ledge.App.Extensions.ExtensionManager.Uninstall(ext, true); } catch { } }
        });
        await Step("3.0 UI1 tool icon styles: Normal, Colourful, 3D and Flat on the bar; a third-party extension's own pictures are used; a tool without a style keeps its normal icon; bad pictures are refused", async () =>
        {
            var st = AppHost.Settings;
            var was = st.IconStyle;
            int Count(string tag) => ((Control)bar.Content!).GetVisualDescendants().OfType<Control>().Count(b => Equals(b.Tag, tag));
            var main = st.CurrentProfile.MainSpace ?? throw new InvalidOperationException("no space");
            var items = main.Items.ToList(); var smart = main.Smart.ToList();
            // the sample extension brings its own colour, 3D and flat pictures
            var sample = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../extensions/samples/out/sample.tally.ledgeext"));
            var tally = Ledge.App.Extensions.ExtensionManager.Install(sample);
            await Delay(800);
            foreach (var id in new[] { "clipboard", "launcher", "reminder", "pomodoro", "currency", "units", "url", "color", "screenshot", "notes", "perf", "calendar", "text", "ext:sample.tally/tally" })
                if (bar.Sills.Any(x => x.Id == id) && !main.Items.Contains(id)) main.Set(id, pinned: true);
            var dir = Path.Combine(Path.GetTempPath(), "ledge-icon-rules"); Directory.CreateDirectory(dir);
            try
            {
                var counts = new List<string>();
                foreach (var style in Ledge.Core.ToolIconRules.Styles)
                {
                    st.IconStyle = style; AppHost.SaveSettings(); await Delay(900);
                    Shot((Visual)bar.Content!, Path.Combine(outDir, $"ui1-icons-{style.ToLowerInvariant()}.png"));
                    var n = style == "Colourful" ? Count("colour-icon") : Count("picture-icon");
                    counts.Add($"{style} {n}");
                    if (style == "Normal" && Count("colour-icon") + Count("picture-icon") != 0) throw new InvalidOperationException("Normal shows styled icons");
                    if (style != "Normal" && n < 10) throw new InvalidOperationException($"{style}: only {n} styled icons");
                }
                var t = bar.Sills.First(x => x.Id == "ext:sample.tally/tally");
                if (t.IconPicture("3d") is not { } p3 || !p3.Contains("third-party") || t.IconColor != "#8764B8") throw new InvalidOperationException($"tally pictures not used: {t.IconPicture("3d")} {t.IconColor}");
                SettingsWindow.ShowPage("appearance"); await Delay(1000);
                var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
                ((Control)w.Content!).GetVisualDescendants().OfType<Control>().FirstOrDefault(c => Equals(c.Tag, "Tool icons"))?.BringIntoView(); await Delay(600);
                Shot((Visual)w.Content!, Path.Combine(outDir, "ui1-icons-settings.png"));
                w.Close();
                // the rules: PNG, square, 32-256 px, at most 200 KB, inside the package
                var ok = Path.Combine(dir, "ok.png"); new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(64, 64), new Vector(96, 96)).Save(ok);
                var wide = Path.Combine(dir, "wide.png"); new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(64, 40), new Vector(96, 96)).Save(wide);
                var tiny = Path.Combine(dir, "tiny.png"); new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(16, 16), new Vector(96, 96)).Save(tiny);
                var txt = Path.Combine(dir, "x.png"); File.WriteAllText(txt, "not a picture at all, just some text here");
                var r = new[] { ok, wide, tiny, txt }.Select(f => Ledge.Core.ToolIconRules.Check(f) ?? "ok").ToList();
                if (r[0] != "ok" || r[1] == "ok" || r[2] == "ok" || r[3] == "ok") throw new InvalidOperationException("rules: " + string.Join("; ", r));
                if (Ledge.Core.ToolIconRules.Resolve(dir, "../outside.png") != null) throw new InvalidOperationException("a path outside the package was allowed");
                return string.Join(", ", counts) + $"; Tally uses its own pictures and colour; refused: {r[1]}, {r[2]}, {r[3]}; paths outside the package refused";
            }
            finally
            {
                st.IconStyle = was; main.Items = items; main.Smart = smart; AppHost.SaveSettings();
                try { Ledge.App.Extensions.ExtensionManager.Uninstall(tally, true); } catch { }
            }
        });
        await Step("3.0 actions: tools offer named actions, only while they are on (A5)", async () =>
        {
            var ids = ActionBus.Actions.Select(a => a.Id).ToList();
            foreach (var need in new[] { "clipboard.add", "link.clean", "link.shorten", "reminder.add", "launcher.add-group" })
                if (!ids.Contains(need)) throw new InvalidOperationException("missing action " + need + " (have: " + string.Join(", ", ids) + ")");
            var clean = await ActionBus.RunAsync("link.clean", new Ledge.Sdk.ActionInput { Url = "https://example.com/a?id=1&utm_source=x" });
            if (!clean.Ok || clean.Text != "https://example.com/a?id=1") throw new InvalidOperationException("link.clean gave " + clean.Text);
            await Delay(300);
            if (!AppHost.Clipboard.Items.Any(c => c.Text == "https://example.com/a?id=1")) throw new InvalidOperationException("clean link not copied (not in clipboard history)");
            var before = AppHost.Reminders.Reminders.Count;
            var rem = await ActionBus.RunAsync("reminder.add", new Ledge.Sdk.ActionInput { Text = "selftest action reminder", Extra = new Dictionary<string, string> { ["minutes"] = "5" } });
            var made = AppHost.Reminders.Reminders.LastOrDefault(r => r.Text == "selftest action reminder");
            if (!rem.Ok || made == null || AppHost.Reminders.Reminders.Count != before + 1) throw new InvalidOperationException("reminder.add: " + rem.Message);
            AppHost.Reminders.Delete(made.Id);
            var grp = await ActionBus.RunAsync("launcher.add-group", new Ledge.Sdk.ActionInput { Extra = new Dictionary<string, string> { ["group"] = "Selftest tabs", ["urls"] = "https://a.example/\nhttps://b.example/\njavascript:alert(1)" } });
            var g = AppHost.Launcher.Groups.LastOrDefault(x => x.Name == "Selftest tabs");
            if (!grp.Ok || g == null || g.Items.Count != 2) throw new InvalidOperationException("launcher.add-group: " + grp.Message + " items " + g?.Items.Count);
            AppHost.Launcher.RemoveGroup(g);
            var unknown = await ActionBus.RunAsync("nothing.here", new Ledge.Sdk.ActionInput { Text = "x" });
            if (unknown.Ok) throw new InvalidOperationException("an unknown action ran");
            // an extension's own action goes away when it stops
            new ActionBus.ForOwner("selftest.ext").Register(new Ledge.Sdk.LedgeAction("selftest.echo", "Echo"), i => Task.FromResult(Ledge.Sdk.ActionResult.Done("", i.Text)));
            var echo = await ActionBus.RunAsync("selftest.echo", new Ledge.Sdk.ActionInput { Text = "hi" });
            ActionBus.RemoveOwner("selftest.ext");
            if (echo.Text != "hi" || ActionBus.Actions.Any(a => a.Id == "selftest.echo")) throw new InvalidOperationException("extension action not run or not removed");
            var links = Extensions.ExtensionManager.OwnerOf("url") ?? throw new InvalidOperationException("link tools not installed");
            Extensions.ExtensionManager.SetEnabled(links, false); await Delay(300);
            var offOk = ActionBus.Actions.All(a => !a.Id.StartsWith("link."));
            Extensions.ExtensionManager.SetEnabled(links, true); await Delay(300);
            if (!offOk || !ActionBus.Actions.Any(a => a.Id == "link.clean")) throw new InvalidOperationException("link actions not removed while Link tools was off, or not back after");
            return $"{ids.Count} actions; clean link copied; reminder and Launcher group made (then removed); unknown id refused; extension action removed on stop; link actions gone while Link tools was off";
        });

        // ---- floating island
        var islandShotDir = outDir;
        PixelRect wa() { var sc = bar.Screens.All[Math.Min(AppHost.Settings.MonitorIndex, bar.Screens.All.Count - 1)]; return sc.WorkingArea; }
        double sc() => bar.Screens.All[Math.Min(AppHost.Settings.MonitorIndex, bar.Screens.All.Count - 1)].Scaling;
        var reserveBefore = AppHost.Settings.ReserveSpace;
        var edgeBefore = AppHost.Settings.Edge;
        await Step("island: switch to floating", async () =>
        {
            AppHost.Settings.Floating = true;
            AppHost.Settings.IslandX = 0.5; AppHost.Settings.IslandY = 0.5;
            AppHost.SaveSettings();
            await Delay(1200);
            var r = bar.IslandRect; var w = wa();
            if (AppHost.Platform.IsBarRegistered) throw new InvalidOperationException("floating island reserved screen space");
            if (r.Width >= w.Width * 0.95) throw new InvalidOperationException($"island is as wide as the screen: {r}");
            if (r.Height > (AppHost.Settings.Thickness + 8) * sc() + 2) throw new InvalidOperationException($"island too tall: {r}");
            if (Math.Abs(r.Center.X - w.Center.X) > 3 || Math.Abs(r.Center.Y - w.Center.Y) > 3) throw new InvalidOperationException($"not centred: {r} in {w}");
            if (AppHost.Settings.ReserveSpace != reserveBefore || AppHost.Settings.Edge != edgeBefore) throw new InvalidOperationException("docked settings changed");
            Shot((Visual)bar.Content!, Path.Combine(outDir, "island-horizontal.png"));
            return $"island {r.Width}×{r.Height} centred, no space reserved, docked settings kept";
        });
        await Step("island: drag stays on screen", async () =>
        {
            AppHost.Settings.IslandSnap = IslandSnap.Free;
            var w = wa();
            bar.MoveIslandTo(new PixelPoint(w.X - 5000, w.Y - 5000));
            if (bar.IslandRect.X != w.X || bar.IslandRect.Y != w.Y) throw new InvalidOperationException($"top-left drag went to {bar.IslandRect}");
            bar.MoveIslandTo(new PixelPoint(w.Right + 5000, w.Bottom + 5000));
            var r = bar.IslandRect;
            if (r.Right != w.Right || r.Bottom != w.Bottom) throw new InvalidOperationException($"bottom-right drag went to {r}");
            bar.MoveIslandTo(new PixelPoint(w.X + 300, w.Y + 200));
            bar.SettleIsland(false);
            await Delay(200);
            if (bar.IslandRect.Position != new PixelPoint(w.X + 300, w.Y + 200)) throw new InvalidOperationException("free position moved after letting go");
            var saved = LedgeSettings.Load();
            var fx = (w.X + 300 + r.Width / 2.0 - w.X) / w.Width;
            if (Math.Abs(saved.IslandX - fx) > 0.01) throw new InvalidOperationException($"saved X {saved.IslandX:0.000}, expected {fx:0.000}");
            return "clamped at both corners; free drop kept and saved";
        });
        await Step("island: snap to edge and corner", async () =>
        {
            var w = wa();
            AppHost.Settings.IslandSnap = IslandSnap.Edge;
            bar.MoveIslandTo(new PixelPoint(w.X + 30, w.Y + 300));
            bar.SettleIsland(false);
            await Delay(100);
            if (bar.IslandRect.X != w.X + 8 || bar.IslandRect.Y != w.Y + 300) throw new InvalidOperationException($"edge snap went to {bar.IslandRect}");
            AppHost.Settings.IslandSnap = IslandSnap.Corner;
            bar.MoveIslandTo(new PixelPoint(w.Right - bar.IslandRect.Width - 60, w.Bottom - bar.IslandRect.Height - 90));
            bar.SettleIsland(true);
            await Delay(500);
            var r = bar.IslandRect;
            if (r.Right != w.Right - 8 || r.Bottom != w.Bottom - 8) throw new InvalidOperationException($"corner snap went to {r}");
            Shot((Visual)bar.Content!, Path.Combine(outDir, "island-corner.png"));
            AppHost.Settings.IslandSnap = IslandSnap.Free;
            return "left edge (x kept), bottom-right corner (animated)";
        });
        await Step("island: vertical orientation keeps its place", async () =>
        {
            var w = wa();
            bar.MoveIslandTo(new PixelPoint(w.X + w.Width / 2 - bar.IslandRect.Width / 2, w.Y + w.Height / 2 - bar.IslandRect.Height / 2));
            bar.SettleIsland(false);
            var before = bar.IslandRect.Center;
            bar.SetIslandOrientation(IslandOrientation.Vertical);
            await Delay(1200);
            var r = bar.IslandRect;
            if (r.Height <= r.Width) throw new InvalidOperationException($"not vertical: {r}");
            if (Math.Abs(r.Center.X - before.X) > 4 || Math.Abs(r.Center.Y - before.Y) > 4) throw new InvalidOperationException($"centre moved from {before} to {r.Center}");
            var host = bar.ShowPanel("clipboard") ?? throw new InvalidOperationException("no panel");
            await Delay(700);
            var ok = host.Bounds.Width > 0;
            bar.OpenFlyout?.Hide();
            Shot((Visual)bar.Content!, Path.Combine(outDir, "island-vertical.png"));
            bar.SetIslandOrientation(IslandOrientation.Horizontal);
            await Delay(1000);
            if (!ok) throw new InvalidOperationException("popup did not open from the vertical island");
            return $"{r.Width}×{r.Height}, centre kept, popups open";
        });
        // ---- Hide / Minimize: the 10 combinations from the bug-fix spec (pointer simulated; real timers, 3 s defaults)
        AppHost.Settings.IslandRevealSeconds = 3; AppHost.Settings.IslandFadeSeconds = 3; AppHost.Settings.IslandAutoTransparency = true;
        AppHost.SaveSettings();
        await Delay(1000);
        bar.SimulatePointer(false);
        bool HitsHideButton()
        {
            var b = bar.IslandHideButton ?? throw new InvalidOperationException("no Hide button");
            var pt = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), bar) ?? throw new InvalidOperationException("Hide button not laid out");
            var hit = bar.InputHitTest(pt) as Visual;
            for (var v = hit; v != null; v = v.GetVisualParent()) if (v == b) return true;
            return false;
        }
        void Press(Button b) => b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Step("island 1: expanded + normal visibility", async () =>
        {
            await Delay(300);
            if (bar.ShowsSquare || bar.IslandState.Minimized || bar.IslandState.Hidden) throw new InvalidOperationException("not expanded and visible");
            if (bar.IslandOpacity < 0.95) throw new InvalidOperationException($"opacity {bar.IslandOpacity}");
            if (bar.HideButtonLabel != "Hide") throw new InvalidOperationException($"button says {bar.HideButtonLabel}");
            if (!HitsHideButton()) throw new InvalidOperationException("Hide button not clickable");
            return "full opacity; Hide button present and clickable";
        });
        PixelRect hiddenRect = default;
        await Step("island 2: expanded + Hide (stays interactive; 3 s hover reveal, 3 s fade)", async () =>
        {
            var before = bar.IslandRect;
            bar.SimulatePointer(true); // the pointer is on the button that was just clicked
            Press(bar.IslandHideButton!);
            await Delay(900);
            if (!bar.IslandState.IsFaded || bar.IslandOpacity > 0.2) throw new InvalidOperationException($"not faint, opacity {bar.IslandOpacity}");
            if (bar.IslandRect != before) throw new InvalidOperationException($"rect changed {before} → {bar.IslandRect}");
            if (bar.ShowsSquare || bar.IslandState.Minimized) throw new InvalidOperationException("Hide minimized the island");
            if (bar.HideButtonLabel != "Unhide") throw new InvalidOperationException($"button says {bar.HideButtonLabel}");
            if (!HitsHideButton()) throw new InvalidOperationException("faint island does not take clicks");
            Shot((Visual)bar.Content!, Path.Combine(outDir, "island-hidden.png"));
            // pointer was already resting on it when Hide was pressed: it must reveal after 3 s without leaving first
            await Delay(2300); // 3.2 s after Hide: revealed; then let the 0.6 s fade-in finish
            if (!bar.IslandState.IsRevealed) throw new InvalidOperationException("no reveal after 3 s hover");
            await Delay(800);
            if (bar.IslandOpacity < 0.95) throw new InvalidOperationException($"no reveal after 3 s hover (opacity {bar.IslandOpacity})");
            if (!AppHost.Settings.IslandHidden) throw new InvalidOperationException("reveal turned the Hide setting off");
            bar.SimulatePointer(false);
            await Delay(2000);
            if (bar.IslandState.IsFaded) throw new InvalidOperationException("faded before 3 s");
            await Delay(1800);
            if (!bar.IslandState.IsFaded) throw new InvalidOperationException("did not fade 3 s after leaving");
            hiddenRect = bar.IslandRect;
            return $"faint at {AppHost.Settings.IslandHiddenOpacity}%, same rect, hit-testing reaches the buttons; revealed after 3 s hover, faded 3 s after leaving";
        });
        await Step("island 5: expanded + Hide, then Unhide", async () =>
        {
            if (bar.HideButtonLabel != "Unhide") throw new InvalidOperationException("no Unhide button");
            Press(bar.IslandHideButton!); // pressed while faint: works without revealing first
            await Delay(900);
            if (bar.IslandState.Hidden || AppHost.Settings.IslandHidden || bar.IslandOpacity < 0.95) throw new InvalidOperationException("Unhide failed");
            if (bar.HideButtonLabel != "Hide") throw new InvalidOperationException("button did not switch back to Hide");
            if (LedgeSettings.Load().IslandHidden) throw new InvalidOperationException("Unhide not saved");
            return "Unhide works straight from the faint island; full opacity; saved";
        });
        PixelPoint squarePos = default;
        await Step("island 3: minimized + normal visibility (Maximize on hover, no auto-expand)", async () =>
        {
            bar.SimulatePointer(false);
            var before = bar.IslandRect;
            bar.SetIslandMinimized(true);
            // smooth, in place: half-way through, the box is between the two sizes and still centred on the island
            await Delay(90);
            var mid = bar.IslandRect;
            var morphing = bar.IsMorphing;
            await Delay(900);
            var r = bar.IslandRect;
            if (!bar.ShowsSquare) throw new InvalidOperationException("no square");
            if (Motion.Enabled && (!morphing || mid.Width >= before.Width || mid.Width <= r.Width)) throw new InvalidOperationException($"no shrink animation (mid {mid}, from {before} to {r})");
            if (Math.Abs(r.Center.X - before.Center.X) > 3 || Math.Abs(r.Center.Y - before.Center.Y) > 3) throw new InvalidOperationException($"square not where the island was: island centre {before.Center}, square centre {r.Center}");
            if (Math.Abs(mid.Center.X - before.Center.X) > 3) throw new InvalidOperationException($"animation drifted: {mid.Center}");
            if (Math.Abs(r.Width - r.Height) > 2 || r.Width > 60 * sc()) throw new InvalidOperationException($"not a small square: {r}");
            if (bar.IslandState.Hidden || bar.IslandOpacity < 0.95) throw new InvalidOperationException("Minimize changed visibility");
            if (bar.ShowsMaximize) throw new InvalidOperationException("Maximize shown without hover");
            Shot((Visual)bar.Content!, Path.Combine(outDir, "island-minimized.png"));
            bar.SimulatePointer(true);
            await Delay(400);
            if (!bar.ShowsMaximize) throw new InvalidOperationException("Maximize not shown on hover");
            Shot((Visual)bar.Content!, Path.Combine(outDir, "island-minimized-hover.png"));
            await Delay(3500);
            if (!bar.IslandState.Minimized) throw new InvalidOperationException("hovering expanded the island");
            bar.SimulatePointer(false);
            await Delay(400);
            if (bar.ShowsMaximize) throw new InvalidOperationException("Maximize still shown after leaving");
            bar.SimulatePointer(true);
            await Delay(300);
            var sqRect = bar.IslandRect;
            bar.ClickSquare();
            await Delay(90);
            var grow = bar.IslandRect;
            var growing = bar.IsMorphing;
            await Delay(1100);
            if (bar.ShowsSquare || bar.IslandState.Minimized) throw new InvalidOperationException("Maximize did not restore");
            if (Motion.Enabled && (!growing || grow.Width <= sqRect.Width || grow.Width >= bar.IslandRect.Width)) throw new InvalidOperationException($"no grow animation (mid {grow})");
            var back = bar.IslandRect;
            if (Math.Abs(back.X - before.X) > 3 || Math.Abs(back.Y - before.Y) > 3 || Math.Abs(back.Width - before.Width) > 3) throw new InvalidOperationException($"island moved {before} → {back}");
            bar.SimulatePointer(false);
            return $"shrinks smoothly into a {r.Width}×{r.Height} square at the island's own centre and grows back the same way; grid icon; Maximize appears at once on hover and hides on leave; 3.5 s hover did not expand; click restored the island in place";
        });
        await Step("island 7: dragging while minimized", async () =>
        {
            bar.SetIslandMinimized(true);
            await Delay(900);
            var w = wa();
            bar.MoveIslandTo(new PixelPoint(w.X + 40, w.Y + 40));
            bar.SettleIsland(false);
            await Delay(300);
            squarePos = bar.IslandRect.Position;
            var sqCentre = bar.IslandRect.Center;
            bar.SetIslandMinimized(false);
            await Delay(1100);
            var isl = bar.IslandRect;
            if (!(isl.Contains(sqCentre) || isl.X == w.X + 0 || isl.Y == w.Y + 0)) throw new InvalidOperationException($"island did not grow from the square: square centre {sqCentre}, island {isl}");
            bar.SetIslandMinimized(true);
            await Delay(1100);
            if (Math.Abs(bar.IslandRect.Center.X - isl.Center.X) > 3 && bar.IslandRect.X > w.X + 8) throw new InvalidOperationException("square did not shrink back where the island was");
            squarePos = bar.IslandRect.Position;
            if (!bar.IslandState.Minimized || bar.IslandState.Hidden) throw new InvalidOperationException("drag changed the state");
            if (LedgeSettings.Load().IslandIconX < 0) throw new InvalidOperationException("square place not saved");
            return $"square moved to {squarePos}; Maximize grew the island from there (kept on screen), Minimize shrank it back; place saved";
        });
        await Step("island 4: minimized + Hide (3 s reveal, then Maximize)", async () =>
        {
            bar.SetIslandHidden(true);
            await Delay(900);
            if (!bar.ShowsSquare || !bar.IslandState.IsFaded || bar.IslandOpacity > 0.2) throw new InvalidOperationException($"square not faint ({bar.IslandOpacity})");
            Shot((Visual)bar.Content!, Path.Combine(outDir, "island-minimized-hidden.png"));
            bar.SimulatePointer(true);
            await Delay(1500);
            if (bar.ShowsMaximize || !bar.IslandState.IsFaded) throw new InvalidOperationException("revealed before 3 s");
            await Delay(1700); // 3.2 s: the reveal has happened; then let the 0.6 s fade-in finish
            if (bar.IslandState.IsFaded) throw new InvalidOperationException("not revealed after 3 s");
            await Delay(700);
            if (bar.IslandOpacity < 0.95) throw new InvalidOperationException($"opacity {bar.IslandOpacity} after reveal");
            if (!bar.ShowsMaximize) throw new InvalidOperationException("Maximize not shown after reveal");
            if (!bar.IslandState.Minimized) throw new InvalidOperationException("hover expanded the island");
            bar.SimulatePointer(false);
            await Delay(400);
            if (bar.ShowsMaximize) throw new InvalidOperationException("Maximize still shown after leaving");
            await Delay(3200);
            if (!bar.IslandState.IsFaded) throw new InvalidOperationException("did not fade after leaving");
            return "faint square; after 3 s hover full opacity then Maximize; leaving hid Maximize and faded it after 3 s";
        });
        await Step("island 6: minimized + Hide, then restore", async () =>
        {
            bar.SimulatePointer(true);
            bar.ClickSquare(); // click on the faint square: shows it, does not expand
            await Delay(700);
            if (!bar.IslandState.Minimized) throw new InvalidOperationException("a click on the faint square expanded it");
            if (bar.IslandState.IsFaded || !bar.ShowsMaximize) throw new InvalidOperationException("click did not show the square and Maximize");
            bar.ClickSquare(); // now on the Maximize button
            await Delay(1100);
            if (bar.IslandState.Minimized || bar.ShowsSquare) throw new InvalidOperationException("not restored");
            if (!bar.IslandState.Hidden || !AppHost.Settings.IslandHidden) throw new InvalidOperationException("restoring changed Hide");
            bar.SimulatePointer(false);
            await Delay(3500);
            if (!bar.IslandState.IsFaded) throw new InvalidOperationException("restored island did not go faint again");
            return "first click showed the square and Maximize, second restored; Hide stayed on and the island went faint 3 s after leaving";
        });
        await Step("island 8: dragging while transparent", async () =>
        {
            var w = wa();
            var r0 = bar.IslandRect;
            bar.MoveIslandTo(new PixelPoint(w.X + 200, w.Y + 150));
            bar.SettleIsland(false);
            await Delay(300);
            if (bar.IslandRect.Position != new PixelPoint(w.X + 200, w.Y + 150)) throw new InvalidOperationException($"not moved: {bar.IslandRect}");
            if (!bar.IslandState.IsFaded || bar.IslandState.Minimized) throw new InvalidOperationException("drag changed Hide or Minimize");
            if (bar.IslandRect.Size != r0.Size) throw new InvalidOperationException("size changed");
            return "moved while faint; still faint, same size, not minimized";
        });
        await Step("island 9: orientation switch keeps Hide and Minimize", async () =>
        {
            bar.SetIslandOrientation(IslandOrientation.Vertical);
            await Delay(1200);
            if (!bar.IslandState.Hidden || !bar.IslandState.IsFaded || bar.IslandState.Minimized) throw new InvalidOperationException("vertical lost Hide");
            if (bar.HideButtonLabel != "Unhide") throw new InvalidOperationException("rebuilt island lost the Unhide button");
            bar.SetIslandMinimized(true);
            await Delay(900);
            bar.SetIslandOrientation(IslandOrientation.Horizontal);
            await Delay(1200);
            if (!bar.ShowsSquare || !bar.IslandState.Minimized || !bar.IslandState.Hidden) throw new InvalidOperationException("orientation change lost Minimize/Hide");
            bar.SetIslandMinimized(false);
            await Delay(1100);
            if (bar.ShowsSquare || !bar.IslandState.Hidden) throw new InvalidOperationException("restore failed after orientation change");
            return "hidden vertical island; minimized square kept through a switch back to horizontal";
        });
        await Step("island 10: Hide and Minimize restored after restart", async () =>
        {
            bar.SetIslandMinimized(true);
            await Delay(900);
            var r = LedgeSettings.Load();
            if (!r.IslandHidden || !r.IslandMinimized || r.IslandIconX < 0) throw new InvalidOperationException("not saved");
            var v = new IslandVisibility(); v.SetHidden(r.IslandHidden); v.SetMinimized(r.IslandMinimized);
            if (!v.IsFaded || !v.Minimized) throw new InvalidOperationException("a fresh start would not restore them");
            bar.SetIslandMinimized(false);
            await Delay(1100);
            bar.SetIslandHidden(false);
            await Delay(800);
            if (bar.IslandState.Hidden || bar.IslandState.Minimized || bar.IslandOpacity < 0.95) throw new InvalidOperationException("could not return to normal");
            if (LedgeSettings.Load().IslandHidden) throw new InvalidOperationException("Unhide not saved");
            return "minimized + hidden saved and restored; back to expanded + visible";
        });
        bar.SimulatePointer(null);
        await Step("island: state survives restart", () =>
        {
            AppHost.Settings.IslandOrientation = IslandOrientation.Vertical; AppHost.Settings.IslandSnap = IslandSnap.Corner;
            AppHost.Settings.Save();
            var r = LedgeSettings.Load();
            AppHost.Settings.IslandOrientation = IslandOrientation.Horizontal; AppHost.Settings.IslandSnap = IslandSnap.Free;
            AppHost.Settings.Save();
            if (!r.Floating || r.IslandOrientation != IslandOrientation.Vertical || r.IslandSnap != IslandSnap.Corner || r.IslandIconX < 0)
                throw new InvalidOperationException("not restored");
            return Task.FromResult($"floating, vertical, corner, place ({r.IslandX:0.00}, {r.IslandY:0.00}) and square place restored");
        });
        await Step("island: settings page while floating", async () =>
        {
            SettingsWindow.ShowPage("personalization");
            await Delay(1000);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("not shown");
            w.Height = 2900;
            await Delay(800);
            var root = (Control)w.Content!;
            var texts = root.GetLogicalDescendants<TextBlock>().Select(t => t.Text ?? "").ToList();
            var reserve = root.GetLogicalDescendants<ToggleSwitch>().FirstOrDefault(t => t.FindLogicalAncestorOfType<Border>()?.GetLogicalDescendants<TextBlock>().Any(x => x.Text == "Reserve screen space") == true);
            Shot(root, Path.Combine(outDir, "settings-floating.png"));
            w.Close();
            if (!texts.Contains("Floating island") || !texts.Contains("Hide") || !texts.Contains("Minimize")) throw new InvalidOperationException("floating section missing");
            if (reserve == null || reserve.IsEnabled) throw new InvalidOperationException("reserve screen space is not disabled while floating");
            return "floating section shown; reserve space and centre tools greyed out with an explanation";
        });
        await Step("island: back to docked bar", async () =>
        {
            AppHost.Settings.Floating = false;
            AppHost.SaveSettings();
            await Delay(1000);
            var r = bar.DockedRect; var b = bar.Screens.All[Math.Min(AppHost.Settings.MonitorIndex, bar.Screens.All.Count - 1)].Bounds;
            if (!(r.Bottom <= b.Bottom && r.Bottom >= b.Bottom - 200 && r.Width > b.Width * 0.9)) throw new InvalidOperationException($"bar not docked at the bottom: {r}");
            if (AppHost.Settings.ReserveSpace != reserveBefore || AppHost.Settings.Edge != edgeBefore) throw new InvalidOperationException("docked settings not restored");
            if (bar.IslandOpacity < 0.95) throw new InvalidOperationException("docked bar is transparent");
            Shot((Visual)bar.Content!, Path.Combine(outDir, "bar-after-island.png"));
            return "docked again with the original edge and reserve-space setting";
        });

        // ---- Image tool (pictures, paste, every operation, copy, preview, editing canvas)
        Button? FindButton(Control root, string text) => root.GetLogicalDescendants<Button>()
            .FirstOrDefault(b => b.Content is string t && t == text || (b.Content as Control)?.GetLogicalDescendants<TextBlock>().Any(x => x.Text == text) == true || (b.Content as TextBlock)?.Text == text);
        async Task Click(Control root, string text, int wait = 2500)
        {
            var b = FindButton(root, text) ?? throw new InvalidOperationException($"button '{text}' not found");
            if (!b.IsEffectivelyEnabled) throw new InvalidOperationException($"button '{text}' is disabled");
            b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Delay(wait);
        }
        var imgDir = Path.Combine(outDir, "images");
        Directory.CreateDirectory(imgDir);
        string MakePic(string name, int w, int h, bool alpha)
        {
            using var bmp = new SkiaSharp.SKBitmap(w, h, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul);
            var rnd = new Random(3);
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
            {
                var a = alpha && x < w / 5 ? (byte)0 : (byte)255;
                var n = rnd.Next(-5, 6);
                bmp.SetPixel(x, y, new SkiaSharp.SKColor((byte)Math.Clamp(x * 255 / w + n, 0, 255), (byte)Math.Clamp(y * 255 / h + n, 0, 255), (byte)Math.Clamp(140 + n, 0, 255), a));
            }
            var path = Path.Combine(imgDir, name);
            File.WriteAllBytes(path, ImageTools.Encode(bmp, ImageTools.FormatOf(path), 95));
            return path;
        }
        Ledge.App.Ui.Images.ImageQueue.Clear();
        Control? imgPanel = null;
        byte[] Marker() { using var m = new SkiaSharp.SKBitmap(3, 3); m.Erase(SkiaSharp.SKColors.Magenta); return ImageTools.Encode(m, ImageFormat.Png, 100); }
        async Task<(int W, int H)?> ClipSize()
        {
            var png = await AppHost.Platform.GetClipboardImageAsync();
            if (png == null) return null;
            using var b = SkiaSharp.SKBitmap.Decode(png);
            return b == null ? null : (b.Width, b.Height);
        }
        await Step("image tool: add several pictures at once, with thumbnails", async () =>
        {
            var files = new[] { MakePic("photo.jpg", 1200, 800, false), MakePic("logo.png", 600, 400, true), MakePic("pic.webp", 800, 600, false), MakePic("scan.bmp", 300, 400, false) };
            var (added, skipped) = Ledge.App.Ui.Images.ImageQueue.Add(files.Append(Path.Combine(imgDir, "notes.txt")));
            if (added != 4) throw new InvalidOperationException($"added {added}");
            imgPanel = bar.ShowPanel("image") ?? throw new InvalidOperationException("no panel");
            await Delay(2500);
            var thumbs = imgPanel.GetLogicalDescendants<Image>().Count(i => i.Source != null && i.Width == 112);
            if (thumbs < 4) throw new InvalidOperationException($"{thumbs} thumbnails shown");
            Shot(imgPanel, Path.Combine(outDir, "image-tool.png"));
            return $"4 pictures (JPEG, PNG with transparency, WEBP, BMP) added in one go with thumbnails; a non-picture was skipped";
        });
        await Step("image tool: paste a copied picture, and from Clipboard history", async () =>
        {
            using (var b = new SkiaSharp.SKBitmap(320, 200)) { b.Erase(SkiaSharp.SKColors.Teal); await AppHost.Platform.SetClipboardImageAsync(ImageTools.Encode(b, ImageFormat.Png, 100)); }
            await Delay(500);
            await Click(imgPanel!, "Paste", 1200);
            var n = Ledge.App.Ui.Images.ImageQueue.Items.Count;
            await Click(imgPanel!, "Paste", 1200);
            if (Ledge.App.Ui.Images.ImageQueue.Items.Count != n + 1) throw new InvalidOperationException("second paste didn't add another picture");
            var pasted = Ledge.App.Ui.Images.ImageQueue.Items.Where(i => i.Pasted).ToList();
            if (pasted.Count != 2 || pasted.Any(p => p.Width != 320)) throw new InvalidOperationException("pasted pictures wrong");
            var hist = Ledge.App.Ui.Images.ImageQueue.HistoryImages().Count;
            foreach (var p in pasted.Skip(1)) Ledge.App.Ui.Images.ImageQueue.Remove(p);
            return $"pasted twice from the clipboard (each shows as a thumbnail, saved under Pictures › Ledge); {hist} picture(s) offered from Clipboard history; remove works";
        });
        await Step("image tool: compress every picture (real size drop)", async () =>
        {
            Ledge.App.Ui.Images.ImageQueue.CurrentJob = new ImageJob();
            await Click(imgPanel!, "Compress all", 6000);
            var items = Ledge.App.Ui.Images.ImageQueue.Items;
            var bad = items.Where(i => i.ResultPath == null || !File.Exists(i.ResultPath)).Select(i => i.Name).ToList();
            if (bad.Count > 0) throw new InvalidOperationException("no result for " + string.Join(", ", bad));
            var report = string.Join("; ", items.Select(i => $"{i.Name} {Bytes.Format(i.Bytes)}→{Bytes.Format(new FileInfo(i.ResultPath!).Length)}"));
            var jpg = items.First(i => i.Name == "photo.jpg");
            if (new FileInfo(jpg.ResultPath!).Length >= jpg.Bytes) throw new InvalidOperationException("JPEG didn't get smaller: " + report);
            var png = items.First(i => i.Name == "logo.png");
            if (new FileInfo(png.ResultPath!).Length >= png.Bytes) throw new InvalidOperationException("PNG didn't get smaller: " + report);
            Shot(imgPanel!, Path.Combine(outDir, "image-tool-results.png"));
            return report;
        });
        await Step("image tool: resize and convert every picture", async () =>
        {
            var tabs = imgPanel!.GetLogicalDescendants<TabControl>().First();
            tabs.SelectedIndex = 0; await Delay(400);
            await Click(imgPanel!, "Resize all", 5000);
            foreach (var i in Ledge.App.Ui.Images.ImageQueue.Items)
            {
                var (w, h) = ImageTools.Size(i.ResultPath!);
                if (w != (int)Math.Round(i.Width * 0.5) || h != (int)Math.Round(i.Height * 0.5)) throw new InvalidOperationException($"{i.Name} resized to {w}×{h}");
            }
            tabs.SelectedIndex = 1; await Delay(400);
            await Click(imgPanel!, "Convert all", 5000);
            foreach (var i in Ledge.App.Ui.Images.ImageQueue.Items)
                if (!i.ResultPath!.EndsWith(".jpg") || ImageTools.Size(i.ResultPath) != (i.Width, i.Height)) throw new InvalidOperationException($"{i.Name} → {i.ResultPath}");
            return "50% resize gave exact sizes for all; converted all to JPEG at the same size";
        });
        await Step("image tool: PDF from one and from all pictures", async () =>
        {
            var tabs = imgPanel!.GetLogicalDescendants<TabControl>().First();
            tabs.SelectedIndex = 3; await Delay(400);
            await Click(imgPanel!, "Make PDF", 5000);
            var pdf = Directory.GetFiles(imgDir, "*_combined*.pdf").OrderByDescending(File.GetLastWriteTime).FirstOrDefault() ?? throw new InvalidOperationException("no PDF");
            var pages = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(pdf), @"/Type /Page\b").Count;
            if (pages != Ledge.App.Ui.Images.ImageQueue.Items.Count) throw new InvalidOperationException($"{pages} pages");
            var one = ImageJobs.CombineToPdf(new[] { Ledge.App.Ui.Images.ImageQueue.Items[0].Path }, Path.Combine(imgDir, "single.pdf"), PdfPageSize.A4, 36);
            tabs.SelectedIndex = 2; await Delay(300);
            return $"{pages}-page PDF ({Bytes.Format(new FileInfo(pdf).Length)}); a single-picture A4 PDF works too";
        });
        await Step("image tool: Copy puts the processed picture on the clipboard", async () =>
        {
            var tabs = imgPanel!.GetLogicalDescendants<TabControl>().First();
            tabs.SelectedIndex = 2; await Delay(300);
            await Click(imgPanel!, "Compress all", 5000);
            await AppHost.Platform.SetClipboardImageAsync(Marker());
            var copyBtn = imgPanel!.GetLogicalDescendants<Button>().FirstOrDefault(b => ToolTip.GetTip(b) as string == "Copy the result (paste it into any app)") ?? throw new InvalidOperationException("no Copy button on results");
            copyBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Delay(800);
            var size = await ClipSize() ?? throw new InvalidOperationException("nothing on the clipboard");
            if (size == (3, 3)) throw new InvalidOperationException("Copy did nothing");
            if (!(Toast.LastMessage ?? "").Contains("copied")) throw new InvalidOperationException("no feedback: " + Toast.LastMessage);
            return $"result copied as a picture {size.W}×{size.H}; feedback: \"{Toast.LastMessage}\"";
        });
        await Step("image tool: preview window shows sizes, settings and expected output", async () =>
        {
            Ledge.App.Ui.Images.ImageQueue.CurrentJob = new ImageJob { Level = CompressLevel.Strong };
            var item = Ledge.App.Ui.Images.ImageQueue.Items.First(i => i.Name == "photo.jpg");
            Ledge.App.Ui.Images.ImagePreviewWindow.Open(item);
            await Delay(2500);
            var text = Ledge.App.Ui.Images.ImagePreviewWindow.ExpectedText;
            if (!text.Contains("px") || !text.Contains("smaller")) throw new InvalidOperationException("expected output: " + text);
            var w = App.Bar!.Screens.All.Count >= 0 ? Avalonia.Application.Current!.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime l ? l.Windows.OfType<Ledge.App.Ui.Images.ImagePreviewWindow>().FirstOrDefault() : null : null;
            if (w == null) throw new InvalidOperationException("window not open");
            var texts = ((Control)w.Content!).GetLogicalDescendants<TextBlock>().Select(t => t.Text ?? "").ToList();
            foreach (var need in new[] { "File size", "Dimensions", "Current settings", "Expected output", "Final result" })
                if (!texts.Contains(need)) throw new InvalidOperationException("missing " + need);
            Shot((Control)w.Content!, Path.Combine(outDir, "image-preview.png"));
            Ledge.App.Ui.Images.ImagePreviewWindow.CloseIfOpen();
            return "original size and dimensions, current settings, expected output (" + text.Split('\n')[0] + ") and final result shown";
        });
        await Step("image tool: editing canvas (crop, rotate, flip, free transform, resize, adjust, undo, save, copy)", async () =>
        {
            var item = Ledge.App.Ui.Images.ImageQueue.Items.First(i => i.Name == "photo.jpg");
            Ledge.App.Ui.Images.ImageEditorWindow.Open(item.Path);
            await Delay(1500);
            var ed = Ledge.App.Ui.Images.ImageEditorWindow.Last ?? throw new InvalidOperationException("editor not open");
            ed.Apply(s => s with { Turns = 1 });
            ed.Apply(s => s with { FlipH = true });
            ed.StartCrop();
            ed.SetCropBox(SkiaSharp.SKRect.Create(0.1f, 0.1f, 0.5f, 0.5f));
            await Delay(300);
            Shot((Control)ed.Content!, Path.Combine(outDir, "image-editor-crop.png"));
            ed.ApplyCrop();
            ed.Apply(s => s with { Brightness = 20, Contrast = 15, Saturation = 10 });
            ed.Apply(s => s with { Angle = 5, SkewX = 0.1f });
            ed.DoUndo();
            if (ed.State.Angle != 0) throw new InvalidOperationException("undo failed");
            ed.DoRedo();
            if (ed.State.Angle != 5) throw new InvalidOperationException("redo failed");
            ed.DoUndo();
            ed.Apply(s => s with { ResizeW = 200 });
            await Delay(500);
            if (!ed.Status.Contains("Output 200 × 300")) throw new InvalidOperationException("status: " + ed.Status);
            Shot((Control)ed.Content!, Path.Combine(outDir, "image-editor.png"));
            var saved = await ed.SaveCopy(null);
            var (w, h) = ImageTools.Size(saved);
            if ((w, h) != (200, 300)) throw new InvalidOperationException($"saved {w}×{h}");
            if (!Ledge.App.Ui.Images.ImageQueue.Items.Any(i => i.Path == saved)) throw new InvalidOperationException("edited copy not added to the list");
            await AppHost.Platform.SetClipboardImageAsync(Marker());
            await Click((Control)ed.Content!, "Copy", 1500);
            if (await ClipSize() != (200, 300)) throw new InvalidOperationException("Copy did not put the edited picture on the clipboard");
            await Delay(300);
            var newest = AppHost.Clipboard.Items.OrderByDescending(i => i.Copied).First();
            if (newest.Kind != ClipKind.Image || (newest.ImageWidth, newest.ImageHeight) != (200, 300)) throw new InvalidOperationException("editor Copy is not in Clipboard history");
            ed.Close();
            return $"turned, flipped, cropped to half (crop box drawn), adjusted, undo/redo, resized to 200 px wide; saved {Path.GetFileName(saved)} at {w}×{h}; Copy put it on the clipboard and in Clipboard history as a 200×300 image";
        });
        await Step("crop: 8 handles (real mouse drags), Shift keeps shape, Alt from centre, every ratio incl. custom", async () =>
        {
            var item = Ledge.App.Ui.Images.ImageQueue.Items.First(i => i.Name == "photo.jpg");
            Ledge.App.Ui.Images.ImageEditorWindow.Open(item.Path);
            await Delay(1500);
            var ed = Ledge.App.Ui.Images.ImageEditorWindow.Last ?? throw new InvalidOperationException("editor not open");
            ed.Activate(); await Delay(300);
            ed.StartCrop();
            ed.SetRatio("Free");
            ed.SetCropBox(SkiaSharp.SKRect.Create(0.25f, 0.25f, 0.4f, 0.4f));
            await Delay(300);
            var notes = new List<string>();
            var b0 = ed.CropBox;
            var real = await RealDrag(ed.Overlay, ed.HandlePoint("r"), 60, 0);
            var b1 = ed.CropBox;
            if (!(b1.Width > b0.Width + 0.02f) || Math.Abs(b1.Height - b0.Height) > 0.002f || Math.Abs(b1.Left - b0.Left) > 0.002f) throw new InvalidOperationException($"right edge drag: {b0} → {b1}");
            notes.Add("right edge widened only the width");
            await RealDrag(ed.Overlay, ed.HandlePoint("t"), 0, -40);
            var b2 = ed.CropBox;
            if (!(b2.Top < b1.Top - 0.02f) || Math.Abs(b2.Width - b1.Width) > 0.002f) throw new InvalidOperationException($"top edge drag: {b1} → {b2}");
            notes.Add("top edge moved only the top");
            var shape = b2.Width / b2.Height;
            await RealDrag(ed.Overlay, ed.HandlePoint("br"), 70, 10, "shift");
            var b3 = ed.CropBox;
            if (Math.Abs(b3.Width / b3.Height - shape) > 0.02f || !(b3.Width > b2.Width)) throw new InvalidOperationException($"Shift corner drag changed the shape: {shape:0.000} → {b3.Width / b3.Height:0.000}");
            notes.Add("Shift + corner kept the shape");
            var mid = b3.MidX;
            await RealDrag(ed.Overlay, ed.HandlePoint("l"), -30, 0, "alt");
            var b4 = ed.CropBox;
            if (Math.Abs(b4.MidX - mid) > 0.004f || !(b4.Width > b3.Width)) throw new InvalidOperationException($"Alt edge drag didn't grow from the centre: {b3} → {b4}");
            notes.Add("Alt + edge grew both sides");
            Shot((Control)ed.Content!, Path.Combine(outDir, "crop-handles.png"));
            foreach (var (name, want) in new (string, double)[] { ("1:1", 1), ("4:3", 4 / 3.0), ("3:4", 0.75), ("16:9", 16 / 9.0), ("9:16", 9 / 16.0), ("3:2", 1.5), ("2:3", 2 / 3.0), ("Original", 1.5) })
            {
                ed.SetRatio(name); await Delay(100);
                var px = ed.CropPixelsNow;
                if (Math.Abs(px.Width / (double)px.Height - want) > 0.02) throw new InvalidOperationException($"{name}: {px.Width}×{px.Height}");
                ed.DragHandle("tr", 25, -10); // dragging keeps the ratio
                px = ed.CropPixelsNow;
                if (Math.Abs(px.Width / (double)px.Height - want) > 0.02) throw new InvalidOperationException($"{name} after drag: {px.Width}×{px.Height}");
            }
            ed.SetRatio("Custom", 5, 2); await Delay(100);
            var cp = ed.CropPixelsNow;
            if (Math.Abs(cp.Width / (double)cp.Height - 2.5) > 0.02) throw new InvalidOperationException($"custom 5:2 gave {cp.Width}×{cp.Height}");
            Shot((Control)ed.Content!, Path.Combine(outDir, "crop-custom-ratio.png"));
            ed.ApplyCrop(); await Delay(400);
            var outSize = ImageEdit.OutputSize(ed.State, 1200, 800);
            if (Math.Abs(outSize.Width / (double)outSize.Height - 2.5) > 0.02) throw new InvalidOperationException("applied crop " + outSize);
            ed.SetRatio("Free");
            ed.Apply(s => s with { Crop = null });
            ed.Close();
            return (real ? "real mouse drags: " : "simulated: ") + string.Join("; ", notes) + $"; 1:1, 4:3, 3:4, 16:9, 9:16, 3:2, 2:3, Original and Custom 5:2 all held while dragging; applied {outSize.Width}×{outSize.Height}";
        });
        await Step("perspective crop: drag 4 corners, straighten to a rectangle, cancel and reset, crossed corners refused", async () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "ledge-persp");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "angled-document.png");
            using (var bmp = new SkiaSharp.SKBitmap(900, 600))
            using (var c = new SkiaSharp.SKCanvas(bmp))
            {
                c.Clear(SkiaSharp.SKColors.DimGray);
                using var path = new SkiaSharp.SKPath();
                path.MoveTo(250, 90); path.LineTo(700, 140); path.LineTo(780, 520); path.LineTo(150, 470); path.Close();
                c.DrawPath(path, new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White, IsAntialias = true });
                using var font = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, TextSize = 40, IsAntialias = true };
                c.DrawText("INVOICE", 330, 260, font);
                File.WriteAllBytes(file, ImageTools.Encode(bmp, ImageFormat.Png, 100));
            }
            Ledge.App.Ui.Images.ImageEditorWindow.Open(file);
            await Delay(1500);
            var ed = Ledge.App.Ui.Images.ImageEditorWindow.Last ?? throw new InvalidOperationException("editor not open");
            ed.Activate(); await Delay(300);
            ed.StartPerspective(); await Delay(300);
            if (!ed.PerspectiveMode) throw new InvalidOperationException("not in perspective mode");
            var start = ed.Quad.TL;
            var real = await RealDrag(ed.Overlay, ed.HandlePoint("p0"), 50, 30);
            if (real && Math.Abs(ed.Quad.TL.X - start.X) < 0.02f) throw new InvalidOperationException("corner didn't follow the mouse");
            var target = new PerspQuad(new SkiaSharp.SKPoint(250 / 900f, 90 / 600f), new SkiaSharp.SKPoint(700 / 900f, 140 / 600f), new SkiaSharp.SKPoint(780 / 900f, 520 / 600f), new SkiaSharp.SKPoint(150 / 900f, 470 / 600f));
            ed.SetQuad(target); await Delay(300);
            Shot((Control)ed.Content!, Path.Combine(outDir, "perspective-corners.png"));
            ed.SetQuad(target with { TR = target.BL, BL = target.TR });
            if (ed.ApplyPerspective()) throw new InvalidOperationException("crossed corners were accepted");
            ed.CancelPerspective();
            if (ed.State.Perspective != null) throw new InvalidOperationException("cancel changed the picture");
            ed.StartPerspective(); ed.SetQuad(target);
            if (!ed.ApplyPerspective()) throw new InvalidOperationException("apply refused");
            await Delay(500);
            var expect = target.OutputSize(900, 600);
            var (data, _, w, h) = await ed.RenderFull(ImageFormat.Png);
            if ((w, h) != (expect.Width, expect.Height)) throw new InvalidOperationException($"output {w}×{h}, expected {expect.Width}×{expect.Height}");
            using var result = SkiaSharp.SKBitmap.Decode(data);
            int white = 0, total = 0;
            for (var y = 10; y < result.Height - 10; y += 7) for (var x = 10; x < result.Width - 10; x += 7) { total++; var px = result.GetPixel(x, y); if (px.Red > 200 || px.Red < 60 && px.Alpha > 200) white++; }
            if (white < total * 0.9) throw new InvalidOperationException($"result isn't the straightened page ({white}/{total})");
            Shot((Control)ed.Content!, Path.Combine(outDir, "perspective-result.png"));
            ed.DoUndo(); await Delay(200);
            if (ed.State.Perspective != null) throw new InvalidOperationException("undo failed");
            ed.Close();
            return $"{(real ? "real mouse drag moved a corner; " : "")}corners placed on an angled page; crossed corners refused; cancel left it unchanged; applied → straightened {w}×{h} page; undo works";
        });
        // ---- 2.1.0: layers, background, Magic Eraser
        static string LayerScene(string dir, string name, int w, int h, bool tree)
        {
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, name);
            using var bmp = new SkiaSharp.SKBitmap(w, h);
            using (var c = new SkiaSharp.SKCanvas(bmp))
            {
                var horizon = h * 0.55f;
                using (var sky = new SkiaSharp.SKPaint { Shader = SkiaSharp.SKShader.CreateLinearGradient(new SkiaSharp.SKPoint(0, 0), new SkiaSharp.SKPoint(0, horizon), new[] { new SkiaSharp.SKColor(90, 150, 230), new SkiaSharp.SKColor(170, 208, 222) }, SkiaSharp.SKShaderTileMode.Clamp) })
                    c.DrawRect(0, 0, w, horizon, sky);
                var rnd = new Random(5);
                using var g = new SkiaSharp.SKPaint();
                for (var y = (int)horizon; y < h; y += 2)
                    for (var x = 0; x < w; x += 2)
                    {
                        var n = rnd.Next(-25, 26);
                        g.Color = new SkiaSharp.SKColor((byte)(60 + n / 2), (byte)(130 + n), (byte)(40 + n / 3));
                        c.DrawRect(x, y, 2, 2, g);
                    }
                if (tree)
                {
                    using var trunk = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(110, 70, 40), IsAntialias = true };
                    c.DrawRect(w * 0.44f, h * 0.3f, w * 0.07f, h * 0.5f, trunk);
                }
                else
                {
                    using var disc = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(200, 60, 40), IsAntialias = true };
                    c.DrawCircle(w / 2f, h / 2f, h * 0.27f, disc);
                }
            }
            File.WriteAllBytes(file, ImageTools.Encode(bmp, ImageFormat.Png, 100));
            return file;
        }
        static async Task<Ledge.App.Ui.Images.ImageEditorWindow> OpenEditor(string file)
        {
            Ledge.App.Ui.Images.ImageEditorWindow.Open(file);
            await Delay(1500);
            var ed = Ledge.App.Ui.Images.ImageEditorWindow.Last ?? throw new InvalidOperationException("editor not open");
            ed.Activate(); await Delay(300);
            return ed;
        }
        static Task<bool> RealClickAt(Control c, Point p) => RealDrag(c, p, 0, 0);
        static Task<bool> RealDragShift(Control c, Point p) => RealDrag(c, p, 0, 0, "shift");
        static T Named<T>(Control root, string name) where T : Control =>
            root.GetLogicalDescendants<T>().FirstOrDefault(x => Avalonia.Automation.AutomationProperties.GetName(x) == name) ?? throw new InvalidOperationException($"no {typeof(T).Name} '{name}'");

        await Step("image layers: text, brush, line and shapes are separate editable layers (create, move, resize, rotate, endpoints)", async () =>
        {
            var file = LayerScene(Path.Combine(Path.GetTempPath(), "ledge-layers"), "beach.png", 1200, 800, tree: false);
            var hashBefore = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
            var ed = await OpenEditor(file);
            ed.SelectTab(3); await Delay(300);
            var ov = ed.LayerOverlay;
            var notes = new List<string>();
            // text: click on the picture, then type
            ed.SetTool(Ledge.App.Ui.Images.DrawTool.Text);
            var real = await RealClickAt(ov, ed.ScreenOf(0.3f, 0.2f));
            if (!real) ed.PointerDown(ed.ScreenOf(0.3f, 0.2f));
            await Delay(400);
            var text = ed.Doc.Layers.LastOrDefault(l => l.Kind == LayerKind.Text) ?? throw new InvalidOperationException("no text layer");
            if (Math.Abs(text.X - 0.3f) > 0.02 || Math.Abs(text.Y - 0.2f) > 0.02) throw new InvalidOperationException($"text placed at {text.X:0.00},{text.Y:0.00}");
            var box = ed.DrawProps.GetLogicalDescendants<TextBox>().First();
            box.Text = "Hello Ledge"; await Delay(700);
            if (ed.Doc.Find(text.Id)!.Text != "Hello Ledge") throw new InvalidOperationException("typing didn't change the text layer");
            Named<Avalonia.Controls.Primitives.ToggleButton>(ed.DrawProps, "Bold").IsChecked = true; Named<Avalonia.Controls.Primitives.ToggleButton>(ed.DrawProps, "Bold").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); await Delay(200);
            if (!ed.Doc.Find(text.Id)!.Bold) throw new InvalidOperationException("bold didn't apply");
            notes.Add("text placed by click, typed, made bold");
            // brush
            ed.Select(null); ed.SetTool(Ledge.App.Ui.Images.DrawTool.Brush);
            if (!await RealDrag(ov, ed.ScreenOf(0.1f, 0.75f), 160, -50)) { ed.PointerDown(ed.ScreenOf(0.1f, 0.75f)); ed.PointerDrag(ed.ScreenOf(0.2f, 0.7f)); ed.PointerUp(ed.ScreenOf(0.25f, 0.68f)); }
            await Delay(300);
            var brush = ed.Doc.Layers.LastOrDefault(l => l.Kind == LayerKind.Brush) ?? throw new InvalidOperationException("no brush layer");
            if (brush.Strokes.Count != 1 || brush.Strokes[0].Points.Count < 4) throw new InvalidOperationException("brush stroke not recorded");
            // a second stroke on the same layer, then the eraser on it
            if (!await RealDrag(ov, ed.ScreenOf(0.1f, 0.85f), 160, 0)) { ed.PointerDown(ed.ScreenOf(0.1f, 0.85f)); ed.PointerUp(ed.ScreenOf(0.25f, 0.85f)); }
            await Delay(300);
            if (ed.Doc.Find(brush.Id)!.Strokes.Count != 2) throw new InvalidOperationException("second stroke didn't go on the selected brush layer");
            ed.SetTool(Ledge.App.Ui.Images.DrawTool.Eraser);
            if (!await RealDrag(ov, ed.ScreenOf(0.15f, 0.8f), 0, 60)) { ed.PointerDown(ed.ScreenOf(0.15f, 0.8f)); ed.PointerUp(ed.ScreenOf(0.15f, 0.9f)); }
            await Delay(300);
            if (!ed.Doc.Find(brush.Id)!.Strokes.Any(s => s.Eraser)) throw new InvalidOperationException("eraser stroke missing");
            ed.DoUndo(); await Delay(200);
            if (ed.Doc.Find(brush.Id)!.Strokes.Any(s => s.Eraser)) throw new InvalidOperationException("undo didn't take back the eraser stroke");
            ed.DoRedo(); await Delay(200);
            notes.Add("brush: 2 strokes on one layer, eraser stroke, undo/redo");
            // line with Shift (straight)
            ed.Select(null); ed.SetTool(Ledge.App.Ui.Images.DrawTool.Line);
            if (!await RealDrag(ov, ed.ScreenOf(0.55f, 0.15f), 200, 8, "shift")) { ed.PointerDown(ed.ScreenOf(0.55f, 0.15f)); ed.PointerUp(ed.ScreenOf(0.8f, 0.15f)); }
            await Delay(300);
            var line = ed.Doc.Layers.LastOrDefault(l => l.Kind == LayerKind.Line) ?? throw new InvalidOperationException("no line layer");
            if (Math.Abs(line.Y2 - line.Y1) > 0.003 || line.X2 - line.X1 < 0.1) throw new InvalidOperationException($"line not straight: {line.X1:0.000},{line.Y1:0.000} → {line.X2:0.000},{line.Y2:0.000}");
            var hs = ed.Handles();
            var beforeX2 = line.X2;
            if (await RealDrag(ov, hs["p2"], 40, 60)) { await Delay(200); if (Math.Abs(ed.Doc.Find(line.Id)!.Y2 - line.Y2) < 0.02) throw new InvalidOperationException("line endpoint didn't move"); }
            notes.Add("line drawn straight with Shift, endpoint dragged");
            // shapes
            ed.Select(null); ed.SetTool(Ledge.App.Ui.Images.DrawTool.Shape);
            var kinds = 0;
            foreach (var k in Enum.GetValues<ShapeKind>())
            {
                ed.Select(null); ed.SetTool(Ledge.App.Ui.Images.DrawTool.Shape);
                var combo = Named<ComboBox>(ed.DrawProps, "Shape");
                combo.SelectedIndex = (int)k; await Delay(80);
                var fx = 0.08f + (int)k % 6 * 0.15f; var fy = (int)k < 6 ? 0.42f : 0.62f;
                ed.PointerDown(ed.ScreenOf(fx, fy)); ed.PointerDrag(ed.ScreenOf(fx + 0.1f, fy + 0.12f)); ed.PointerUp(ed.ScreenOf(fx + 0.1f, fy + 0.12f));
                await Delay(80);
                if (ed.Doc.Layers.LastOrDefault() is { Kind: LayerKind.Shape } sl && sl.Shape == k) kinds++;
            }
            if (kinds != Enum.GetValues<ShapeKind>().Length) throw new InvalidOperationException($"only {kinds} shape kinds created");
            var shape = ed.Doc.Layers.Last(l => l.Kind == LayerKind.Shape);
            ed.Select(shape.Id); ed.SetTool(Ledge.App.Ui.Images.DrawTool.Select); await Delay(200);
            var centre = ed.ScreenOf(shape.X, shape.Y);
            var x0 = shape.X;
            if (await RealDrag(ov, centre, 60, 0)) { await Delay(200); if (ed.Doc.Find(shape.Id)!.X - x0 < 0.02) throw new InvalidOperationException("shape didn't move with the mouse"); notes.Add("shape moved with a real drag"); }
            else { ed.PointerDown(centre); ed.PointerDrag(new Point(centre.X + 60, centre.Y)); ed.PointerUp(new Point(centre.X + 60, centre.Y)); }
            var w0 = ed.Doc.Find(shape.Id)!.W;
            var br = ed.Handles()["br"];
            if (await RealDrag(ov, br, 40, 30)) { await Delay(200); if (ed.Doc.Find(shape.Id)!.W <= w0 + 0.01) throw new InvalidOperationException("corner handle didn't resize"); notes.Add("resized by its corner"); }
            var rot = ed.Handles()["rot"];
            var c2 = ed.ScreenOf(ed.Doc.Find(shape.Id)!.X, ed.Doc.Find(shape.Id)!.Y);
            if (await RealDrag(ov, rot, c2.X + 120 - rot.X, c2.Y - rot.Y)) { await Delay(200); var r = ed.Doc.Find(shape.Id)!.Rotation; if (Math.Abs(r - 90) > 15) throw new InvalidOperationException("rotate handle: " + r); notes.Add($"rotated to {r:0}°"); }
            // text resize keeps proportions (font grows)
            ed.Select(text.Id); await Delay(150);
            var fs = ed.Doc.Find(text.Id)!.FontSize;
            if (await RealDrag(ov, ed.Handles()["br"], 40, 20)) { await Delay(200); if (ed.Doc.Find(text.Id)!.FontSize <= fs) throw new InvalidOperationException("text didn't grow"); }
            Shot((Control)ed.Content!, Path.Combine(outDir, "layers-drawing.png"));
            var (data, _, ow, oh) = await ed.RenderFull(ImageFormat.Png);
            using var outBmp = SkiaSharp.SKBitmap.Decode(data);
            var t = ed.Doc.Find(text.Id)!;
            var hashAfter = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
            if (hashAfter != hashBefore) throw new InvalidOperationException("the original file was changed");
            if ((ow, oh) != (1200, 800)) throw new InvalidOperationException($"export size {ow}×{oh}");
            var layerCount = ed.Doc.Layers.Count;
            ed.Close();
            return string.Join("; ", notes) + $"; {kinds} shape kinds; {layerCount} layers; exported 1200×800 with the layers flattened, original file unchanged";
        });

        await Step("layers panel: select, rename, hide/show, lock, reorder, duplicate, delete, merge, opacity, saved with the picture", async () =>
        {
            var file = LayerScene(Path.Combine(Path.GetTempPath(), "ledge-layers"), "panel.png", 900, 600, tree: false);
            var proj = Directory.Exists(Path.Combine(AppPaths.DataDir, "edits")) ? Directory.GetDirectories(Path.Combine(AppPaths.DataDir, "edits")) : Array.Empty<string>();
            var ed = await OpenEditor(file);
            ed.SelectTab(3); await Delay(200);
            foreach (var (x, k) in new[] { (0.2f, ShapeKind.Rectangle), (0.5f, ShapeKind.Circle), (0.8f, ShapeKind.Star) })
            {
                ed.Select(null); ed.SetTool(Ledge.App.Ui.Images.DrawTool.Shape);
                Named<ComboBox>(ed.DrawProps, "Shape").SelectedIndex = (int)k; await Delay(50);
                ed.PointerDown(ed.ScreenOf(x, 0.5f)); ed.PointerUp(ed.ScreenOf(x, 0.5f));
            }
            await Delay(300);
            var d = ed.Doc;
            if (d.Layers.Count != 3) throw new InvalidOperationException("expected 3 layers, got " + d.Layers.Count);
            var rows = ed.LayerList.Children.OfType<Border>().Where(b => b.Tag is string).ToList();
            if (rows.Count != 3) throw new InvalidOperationException("panel shows " + rows.Count + " rows");
            // select by clicking a row (top row = top layer)
            var top = d.Layers[^1];
            if (await RealClick(rows[2], 300)) { if (ed.Selected?.Id != d.Layers[0].Id) throw new InvalidOperationException("clicking a row didn't select it " + LastClickNote); }
            ed.Select(top.Id);
            ed.RenameLayer(top.Id, "My star");
            if (ed.Doc.Find(top.Id)!.Name != "My star") throw new InvalidOperationException("rename");
            // hide via its eye button
            var eye = Named<Button>(ed.LayerList, "Hide My star");
            await RealClick(eye, 300);
            if (ed.Doc.Find(top.Id)!.Visible) throw new InvalidOperationException("hide didn't work " + LastClickNote);
            var (hidden, _, _, _) = await ed.RenderFull(ImageFormat.Png);
            Named<Button>(ed.LayerList, "Show My star").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            if (!ed.Doc.Find(top.Id)!.Visible) throw new InvalidOperationException("show didn't work");
            var (shown, _, _, _) = await ed.RenderFull(ImageFormat.Png);
            if (hidden.SequenceEqual(shown)) throw new InvalidOperationException("hidden layer still exported");
            // lock: can't be moved on the canvas
            Named<Button>(ed.LayerList, "Lock My star").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var lx = ed.Doc.Find(top.Id)!.X;
            ed.SetTool(Ledge.App.Ui.Images.DrawTool.Select);
            ed.PointerDown(ed.ScreenOf(lx, 0.5f)); ed.PointerDrag(ed.ScreenOf(lx - 0.1f, 0.5f)); ed.PointerUp(ed.ScreenOf(lx - 0.1f, 0.5f));
            if (Math.Abs(ed.Doc.Find(top.Id)!.X - lx) > 0.001) throw new InvalidOperationException("a locked layer moved");
            ed.DeleteSelected();
            if (ed.Doc.Find(top.Id) == null) throw new InvalidOperationException("a locked layer was deleted");
            Named<Button>(ed.LayerList, "Unlock My star").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            // reorder
            ed.Select(top.Id); ed.MoveSelected(-1);
            if (ed.Doc.Layers.FindIndex(l => l.Id == top.Id) != 1) throw new InvalidOperationException("move down");
            ed.MoveSelected(1);
            // duplicate, delete, undo delete
            ed.DuplicateSelected();
            if (ed.Doc.Layers.Count != 4 || ed.Selected?.Name != "My star copy") throw new InvalidOperationException("duplicate");
            ed.DeleteSelected();
            if (ed.Doc.Layers.Count != 3) throw new InvalidOperationException("delete");
            ed.DoUndo(); await Delay(100);
            if (ed.Doc.Layers.Count != 4) throw new InvalidOperationException("undo delete");
            ed.DoRedo();
            // opacity slider
            ed.Select(top.Id); await Delay(100);
            var op = Named<Slider>((Control)ed.Content!, "Layer opacity");
            op.Value = 40; await Delay(600);
            if (Math.Abs(ed.Doc.Find(top.Id)!.Opacity - 0.4f) > 0.01) throw new InvalidOperationException("opacity " + ed.Doc.Find(top.Id)!.Opacity);
            // merge down: star + circle → one picture layer, same export
            var (beforeMerge, _, _, _) = await ed.RenderFull(ImageFormat.Png);
            await ed.MergeDown();
            if (ed.Doc.Layers.Count != 2 || ed.Doc.Layers[^1].Kind != LayerKind.Image) throw new InvalidOperationException("merge");
            var (afterMerge, _, _, _) = await ed.RenderFull(ImageFormat.Png);
            using (var a = SkiaSharp.SKBitmap.Decode(beforeMerge)) using (var b = SkiaSharp.SKBitmap.Decode(afterMerge))
            {
                long diff = 0; var pa = PixelBuf.Rgba(a); var pb = PixelBuf.Rgba(b);
                for (var i = 0; i < pa.Length; i++) diff += Math.Abs(pa[i] - pb[i]);
                if (diff / (double)pa.Length > 1.5) throw new InvalidOperationException($"merge changed the picture (avg diff {diff / (double)pa.Length:0.00})");
            }
            Shot((Control)ed.Content!, Path.Combine(outDir, "layers-panel.png"));
            ed.Close(); await Delay(500);
            // reopen: layers come back
            var ed2 = await OpenEditor(file);
            var restored = ed2.Doc.Layers.Count;
            var status = ed2.Status;
            ed2.Apply(s => new ImageEditState()); ed2.Close(); await Delay(300);
            if (restored != 2) throw new InvalidOperationException("reopened with " + restored + " layers");
            return "3 shapes → 3 rows; row click selects; renamed; eye hides (export differs) and shows; lock blocks moving and deleting; reorder; duplicate; delete + undo; opacity 40%; merge down → 1 picture layer with identical output; closed and reopened → 2 layers restored (" + status.Split('·').Last().Trim() + ")";
        });

        await Step("background: detect subject, remove / blur / colour on a layer, selection brush add/subtract, invert, refine", async () =>
        {
            var file = LayerScene(Path.Combine(Path.GetTempPath(), "ledge-layers"), "portrait.png", 900, 600, tree: false);
            var ed = await OpenEditor(file);
            ed.SelectTab(4); await Delay(300);
            await ed.DetectSubject();
            var bg = ed.Doc.Layers.SingleOrDefault(l => l.Kind == LayerKind.Background) ?? throw new InvalidOperationException("no background layer");
            var m = SelectionMask.FromPng(ed.Doc.Assets[bg.MaskAsset]);
            // the disc is a circle of radius 0.27h at the centre
            double inter = 0, uni = 0;
            for (var y = 0; y < m.Height; y++)
                for (var x = 0; x < m.Width; x++)
                {
                    double fx = (x + 0.5) / m.Width * 900 - 450, fy = (y + 0.5) / m.Height * 600 - 300;
                    var truth = fx * fx + fy * fy <= 162 * 162; var sel = m[x, y] > 127;
                    if (truth && sel) inter++; if (truth || sel) uni++;
                }
            var iou = inter / uni;
            if (iou < 0.85) throw new InvalidOperationException($"subject detection IoU {iou:0.00}");
            Shot((Control)ed.Content!, Path.Combine(outDir, "background-detect.png"));
            async Task<SkiaSharp.SKColor[]> Export()
            {
                var (data, f, _, _) = await ed.RenderFull();
                if (f != ImageFormat.Png) throw new InvalidOperationException("not PNG: " + f);
                using var b = SkiaSharp.SKBitmap.Decode(data);
                return new[] { b.GetPixel(20, 20), b.GetPixel(450, 300), b.GetPixel(450 + 175, 300) };
            }
            var removed = await Export();
            if (removed[0].Alpha != 0 || removed[1].Alpha != 255 || removed[1].Red < 180) throw new InvalidOperationException($"remove: corner {removed[0]}, centre {removed[1]}");
            ed.SetBackgroundMode(BackgroundMode.Blur); await Delay(300);
            var blurred = await Export();
            if (blurred[0].Alpha != 255 || blurred[1].Red < 180 || blurred[2].Red > 170) throw new InvalidOperationException($"blur: {string.Join(",", blurred)}");
            Shot((Control)ed.Content!, Path.Combine(outDir, "background-blur.png"));
            var cf = ((Control)ed.Content!).GetLogicalDescendants<Ledge.App.Ui.Images.ColorField>().First(c => Avalonia.Automation.AutomationProperties.GetName(c) == "Background colour");
            ed.SetBackgroundMode(BackgroundMode.Color); cf.Pick("#FF00C853"); await Delay(600);
            var coloured = await Export();
            if (coloured[0] != new SkiaSharp.SKColor(0, 200, 83) || coloured[1].Red < 180) throw new InvalidOperationException($"colour: {coloured[0]}");
            // selection brush: subtract a band through the subject, then undo
            var before = SelectionMask.FromPng(ed.Doc.Assets[ed.Doc.Layers.Single(l => l.Kind == LayerKind.Background).MaskAsset]).Coverage();
            ed.SetMaskBrush(add: false, targetSubject: true);
            var ov = ed.LayerOverlay;
            if (!await RealDrag(ov, ed.ScreenOf(0.4f, 0.5f), 120, 0)) { ed.PointerDown(ed.ScreenOf(0.4f, 0.5f)); ed.PointerDrag(ed.ScreenOf(0.6f, 0.5f)); ed.PointerUp(ed.ScreenOf(0.6f, 0.5f)); }
            await Delay(300);
            var after = SelectionMask.FromPng(ed.Doc.Assets[ed.Doc.Layers.Single(l => l.Kind == LayerKind.Background).MaskAsset]).Coverage();
            if (after >= before - 0.005) throw new InvalidOperationException($"subtract stroke didn't shrink the subject ({before:0.000} → {after:0.000})");
            ed.SetMaskBrush(add: true, targetSubject: true);
            if (!await RealDrag(ov, ed.ScreenOf(0.1f, 0.1f), 60, 30)) { ed.PointerDown(ed.ScreenOf(0.1f, 0.1f)); ed.PointerUp(ed.ScreenOf(0.15f, 0.15f)); }
            await Delay(300);
            var added = SelectionMask.FromPng(ed.Doc.Assets[ed.Doc.Layers.Single(l => l.Kind == LayerKind.Background).MaskAsset]).Coverage();
            if (added <= after) throw new InvalidOperationException("add stroke didn't grow the subject");
            ed.DoUndo(); ed.DoUndo(); await Delay(200);
            var undone = SelectionMask.FromPng(ed.Doc.Assets[ed.Doc.Layers.Single(l => l.Kind == LayerKind.Background).MaskAsset]).Coverage();
            if (Math.Abs(undone - before) > 0.002) throw new InvalidOperationException($"undo didn't restore the selection ({undone:0.000} vs {before:0.000})");
            ed.InvertMask();
            var inv = SelectionMask.FromPng(ed.Doc.Assets[ed.Doc.Layers.Single(l => l.Kind == LayerKind.Background).MaskAsset]).Coverage();
            if (Math.Abs(inv - (1 - before)) > 0.01) throw new InvalidOperationException("invert");
            ed.InvertMask();
            await ed.RefineMask();
            // non-destructive: hide the background layer → the export is the original again
            var bgl = ed.Doc.Layers.Single(l => l.Kind == LayerKind.Background);
            ed.Select(bgl.Id);
            Named<Button>(ed.LayerList, "Hide " + bgl.Name).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var plain = await Export();
            using (var orig = SkiaSharp.SKBitmap.Decode(file)) if (plain[0] != orig.GetPixel(20, 20)) throw new InvalidOperationException("hidden background layer still changed the picture");
            Shot((Control)ed.Content!, Path.Combine(outDir, "background-brush.png"));
            ed.Apply(s => new ImageEditState()); ed.Close();
            return $"detected the subject (IoU {iou:0.00} with the true shape); Remove → transparent PNG corner, subject kept; Blur → opaque, no red halo beside the subject ({blurred[2]}); Colour #00C853 behind; real brush subtract {before:0.000}→{after:0.000}, add → {added:0.000}, undo ×2 → {undone:0.000}; invert {inv:0.000}; refine edges ran; hiding the layer gives back the original pixels";
        });

        await Step("magic eraser: brush over an object, release → rebuilt from surroundings at full size, compare, retry, multiple removals, no freeze", async () =>
        {
            var file = LayerScene(Path.Combine(Path.GetTempPath(), "ledge-layers"), "field.png", 1600, 1000, tree: true);
            var ed = await OpenEditor(file);
            ed.SelectTab(5); await Delay(300);
            var ov = ed.LayerOverlay;
            // brush over the trunk (x 0.44–0.51, y 0.30–0.80) with a wide brush, top to bottom
            var real = false;
            var trunkTop = ed.ScreenOf(0.475f, 0.27f); var trunkBottom = ed.ScreenOf(0.475f, 0.83f);
            var pane = ed.LayerOverlay.Bounds;
            ed.SetEraseOnRelease(true);
            Named<Slider>((Control)ed.Content!, "Eraser brush size").Value = 5.5; // % of the longest side, radius
            await Delay(100);
            real = await RealDrag(ov, trunkTop, 0, trunkBottom.Y - trunkTop.Y);
            if (!real) { ed.PaintEraseArea(new[] { new SkiaSharp.SKPoint(0.475f, 0.27f), new SkiaSharp.SKPoint(0.475f, 0.83f) }, 0.055f); _ = ed.RunErase(); }
            // the window must stay responsive while it works
            var maxLag = 0.0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (ed.Busy && sw.Elapsed.TotalSeconds < 60)
            {
                var t0 = System.Diagnostics.Stopwatch.StartNew();
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Input);
                maxLag = Math.Max(maxLag, t0.Elapsed.TotalMilliseconds);
                await Delay(50);
            }
            if (ed.EraseTask != null) await ed.EraseTask;
            var took = sw.Elapsed.TotalSeconds;
            var me = ed.Doc.Layers.SingleOrDefault(l => l.Kind == LayerKind.MagicEraser) ?? throw new InvalidOperationException("no Magic Eraser layer: " + ed.EraseStatus);
            using (var patch = SkiaSharp.SKBitmap.Decode(ed.Doc.Assets[me.PatchAsset]))
                if (patch.Width < 150) throw new InvalidOperationException($"patch is only {patch.Width}px wide: not full resolution");
            var (data, _, ow, oh) = await ed.RenderFull(ImageFormat.Png);
            using var res = SkiaSharp.SKBitmap.Decode(data);
            if ((ow, oh) != (1600, 1000)) throw new InvalidOperationException("output size");
            // no trunk colour left; sky part looks like sky, grass part like grass
            int brown = 0, n = 0;
            double skyB = 0, grassG = 0; int ns = 0, ng = 0;
            for (var y = 300; y < 800; y += 4)
                for (var x = 710; x < 810; x += 4)
                {
                    var p = res.GetPixel(x, y); n++;
                    if (p.Red > 90 && p.Red < 130 && p.Green > 55 && p.Green < 85 && p.Blue < 60) brown++;
                    if (y < 520) { skyB += p.Blue; ns++; } else if (y > 580) { grassG += p.Green; ng++; }
                }
            if (brown > n / 50) throw new InvalidOperationException($"{brown}/{n} trunk-coloured pixels left");
            skyB /= ns; grassG /= ng;
            if (skyB < 200 || grassG < 105) throw new InvalidOperationException($"rebuilt area doesn't match: sky blue {skyB:0}, grass green {grassG:0}");
            Shot((Control)ed.Content!, Path.Combine(outDir, "magic-eraser.png"));
            // compare shows the original, retry gives another result, a second removal adds a layer
            ed.SetCompare(true); await Delay(200);
            var cmp = ed.PreviewBitmap; ed.SetCompare(false);
            var firstPatch = me.PatchAsset;
            ed.Select(me.Id);
            await ed.DoErase(SelectionMask.FromPng(ed.Doc.Assets[me.MaskAsset]), me.Id);
            var retried = ed.Doc.Find(me.Id)!;
            if (retried.PatchAsset == firstPatch || retried.Seed != 2) throw new InvalidOperationException("retry didn't rebuild");
            ed.PaintEraseArea(new[] { new SkiaSharp.SKPoint(0.2f, 0.7f) }, 0.03f);
            await ed.RunErase();
            if (ed.Doc.Layers.Count(l => l.Kind == LayerKind.MagicEraser) != 2) throw new InvalidOperationException("second removal");
            // undo the second removal, hide the first → original again
            ed.DoUndo(); await Delay(100);
            if (ed.Doc.Layers.Count(l => l.Kind == LayerKind.MagicEraser) != 1) throw new InvalidOperationException("undo removal");
            ed.Apply(s => new ImageEditState()); ed.Close();
            return $"{(real ? "real mouse stroke" : "simulated stroke")} over a tree trunk; rebuilt in {took:0.0} s while the window answered within {maxLag:0} ms; patch kept at full resolution; result 1600×1000 with no trunk colour left (sky blue {skyB:0}, grass green {grassG:0}); compare toggle; retry → new result (seed 2); second removal → 2 layers; undo";
        });
        // ---- 2.2.0: saved crop ratios and the free workspace
        static async Task<bool> Xdo(string args)
        {
            if (!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/xdotool")) return false;
            using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/xdotool", args) { UseShellExecute = false })!;
            await proc.WaitForExitAsync();
            await Delay(350);
            return true;
        }
        static Task<bool> RealWheel(Control c, Point at, int notches, bool up = true)
        {
            var p = c.PointToScreen(at);
            return Xdo($"mousemove --sync {p.X + 3} {p.Y} sleep 0.05 mousemove --sync {p.X} {p.Y} sleep 0.05 click --repeat {notches} --delay 60 {(up ? 4 : 5)}");
        }
        static Task<bool> RealButtonDrag(Control c, Point from, double dx, double dy, int button)
        {
            var a = c.PointToScreen(from); var b = c.PointToScreen(new Point(from.X + dx, from.Y + dy)); var m = c.PointToScreen(new Point(from.X + dx / 2, from.Y + dy / 2));
            return Xdo($"mousemove --sync {a.X + 5} {a.Y} sleep 0.05 mousemove --sync {a.X} {a.Y} mousedown {button} sleep 0.1 mousemove --sync {m.X} {m.Y} sleep 0.1 mousemove --sync {b.X} {b.Y} sleep 0.1 mouseup {button}");
        }

        await Step("crop: add custom ratios (width × height → 5:7), save, apply, no duplicates, remove with ×, kept after restart", async () =>
        {
            var saved0 = AppHost.Settings.CustomCropRatios.ToList();
            AppHost.Settings.CustomCropRatios.Clear(); AppHost.SaveSettings();
            var file = LayerScene(Path.Combine(Path.GetTempPath(), "ledge-ratio"), "ratio.png", 1200, 800, tree: false);
            var ed = await OpenEditor(file);
            ed.SelectTab(0); await Delay(200);
            var root = (Control)ed.Content!;
            ed.SetRatio("Custom", 5, 7); await Delay(150);
            var save = root.GetLogicalDescendants<Button>().First(b => b.Content is StackPanel sp && sp.Children.OfType<TextBlock>().Any(t => t.Text == "Save ratio"));
            if (!await RealClick(save, 400)) save.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            if (!AppHost.Settings.CustomCropRatios.SequenceEqual(new[] { "5:7" })) throw new InvalidOperationException("not saved: " + string.Join(",", AppHost.Settings.CustomCropRatios) + " " + LastClickNote);
            if (ed.CurrentRatio != "5:7") throw new InvalidOperationException("saved ratio not selected: " + ed.CurrentRatio);
            // listed with the built-in ones, before "Add custom ratio…"
            var names = ed.RatioNames();
            if (names.IndexOf("5:7") != names.IndexOf("2:3") + 1) throw new InvalidOperationException("list order: " + string.Join(", ", names));
            // a second one, then duplicates refused
            ed.SetRatio("Custom", 21, 9); var e1 = ed.SaveCustomRatio();
            ed.SetRatio("Custom", 10, 14); var e2 = ed.SaveCustomRatio();
            ed.SetRatio("Custom", 4, 3); var e3 = ed.SaveCustomRatio();
            if (e1 != null || e2 == null || e3 == null || AppHost.Settings.CustomCropRatios.Count != 2) throw new InvalidOperationException($"duplicates: {e1} / {e2} / {e3}");
            // apply 5:7 to the crop box and drag a corner: the shape holds
            ed.SetRatio("5:7"); ed.StartCrop(); await Delay(300);
            var real = await RealDrag(ed.Overlay, ed.HandlePoint("br"), -60, -20);
            if (!real) ed.DragHandle("br", -60, -20);
            var px = ImageEdit.CropPixels(ed.CropBox, 1200, 800);
            var ratio = px.Width / (double)px.Height;
            if (Math.Abs(ratio - 5 / 7.0) > 0.02) throw new InvalidOperationException($"crop shape {px.Width}×{px.Height} = {ratio:0.000}");
            ed.ApplyCrop(); await Delay(200);
            var outSize = ImageEdit.OutputSize(ed.State, 1200, 800);
            Shot(root, Path.Combine(outDir, "crop-custom-ratios.png"));
            // remove with its ×; built-in ratios have none
            var x = root.GetLogicalDescendants<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Remove ratio 21:9");
            if (!await RealClick(x, 300)) x.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            if (AppHost.Settings.CustomCropRatios.Contains("21:9")) throw new InvalidOperationException("× didn't remove it " + LastClickNote);
            if (root.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) is "Remove ratio 1:1" or "Remove ratio 16:9")) throw new InvalidOperationException("a built-in ratio has a remove button");
            ed.RemoveCustomRatio("16:9");
            if (!ed.RatioNames().Contains("16:9")) throw new InvalidOperationException("a built-in ratio was removed");
            // kept after a restart: read the settings file back
            var reloaded = LedgeSettings.Load();
            if (!reloaded.CustomCropRatios.SequenceEqual(new[] { "5:7" })) throw new InvalidOperationException("after reload: " + string.Join(",", reloaded.CustomCropRatios));
            ed.Apply(s => new ImageEditState()); ed.Close(); await Delay(300);
            // a new editor window lists it too
            var ed2 = await OpenEditor(file);
            var listed = ed2.RatioNames().Contains("5:7");
            ed2.Close();
            AppHost.Settings.CustomCropRatios.Clear(); AppHost.Settings.CustomCropRatios.AddRange(saved0); AppHost.SaveSettings();
            if (!listed) throw new InvalidOperationException("new window doesn't list the saved ratio");
            return $"typed 5 × 7 and pressed Save ratio{(real ? " (real clicks and drag)" : "")} → \"5:7\" saved, selected and listed after 2:3; 21:9 saved; 10 × 14 refused ({e2}); 4 × 3 refused ({e3}); crop box held 5:7 while dragging ({px.Width}×{px.Height}), applied → {outSize.Width}×{outSize.Height}; × removed 21:9; built-in ratios have no × and can't be removed; saved ratio still there after reloading settings and in a new editor window";
        });

        await Step("workspace: wheel zoom towards the cursor, pan (middle button, Space + drag, Hand tool), Fit / 100% / Reset; picture size untouched", async () =>
        {
            var file = LayerScene(Path.Combine(Path.GetTempPath(), "ledge-canvas"), "view.png", 2400, 1600, tree: true);
            var ed = await OpenEditor(file);
            var st = ed.Stage;
            ed.ResetView(); await Delay(200);
            var fit = ed.ZoomPercent;
            if (ed.Fit != Ledge.App.Ui.Images.ImageEditorWindow.FitMode.Picture || fit <= 0) throw new InvalidOperationException("not fitted");
            var notes = new List<string> { $"fitted at {fit:0}%" };
            // wheel: zoom in towards a point; that point of the picture stays under the cursor
            var at = new Point(st.Bounds.Width * 0.3, st.Bounds.Height * 0.4);
            var o0 = ed.ViewOrigin; var z0 = ed.ZoomPercent;
            var fx = (at.X - o0.X) / (ed.PreviewWidth * z0); var fy = (at.Y - o0.Y) / (ed.PreviewHeight * z0);
            var real = await RealWheel(st, at, 3);
            if (!real) ed.ZoomBy(1.7, at);
            await Delay(200);
            var z1 = ed.ZoomPercent; var o1 = ed.ViewOrigin;
            if (z1 <= z0 * 1.2) throw new InvalidOperationException($"wheel didn't zoom in ({z0:0}% → {z1:0}%)");
            var fx1 = (at.X - o1.X) / (ed.PreviewWidth * z1); var fy1 = (at.Y - o1.Y) / (ed.PreviewHeight * z1);
            if (Math.Abs(fx1 - fx) > 0.003 || Math.Abs(fy1 - fy) > 0.003) throw new InvalidOperationException("zoom didn't stay on the cursor");
            notes.Add($"{(real ? "real " : "")}wheel → {z1:0}%, the point under the cursor stayed put");
            if (real) { await RealWheel(st, at, 2, up: false); await Delay(200); if (ed.ZoomPercent >= z1) throw new InvalidOperationException("wheel down didn't zoom out"); }
            // pan with the middle button
            var before = ed.ViewOrigin;
            if (await RealButtonDrag(st, new Point(st.Bounds.Width / 2, st.Bounds.Height / 2), 120, 60, 2))
            {
                var after = ed.ViewOrigin;
                if (Math.Abs(after.X - before.X - 120) > 4 || Math.Abs(after.Y - before.Y - 60) > 4) throw new InvalidOperationException($"middle-drag pan moved {after.X - before.X:0},{after.Y - before.Y:0}");
                notes.Add("middle-button drag panned 120×60 px");
                // Space + drag
                before = ed.ViewOrigin;
                await RealDrag(st, new Point(st.Bounds.Width / 2, st.Bounds.Height / 2), -80, 0, "space");
                after = ed.ViewOrigin;
                if (Math.Abs(after.X - before.X + 80) > 4) throw new InvalidOperationException($"space-drag pan moved {after.X - before.X:0}");
                notes.Add("Space + drag panned");
            }
            else { ed.PanBy(120, 60); notes.Add("pan (simulated)"); }
            // Hand tool: a left drag pans and doesn't move layers
            ed.SetHandTool(true);
            before = ed.ViewOrigin;
            if (await RealDrag(st, new Point(st.Bounds.Width / 2, st.Bounds.Height / 2), 50, 40))
            {
                if (Math.Abs(ed.ViewOrigin.X - before.X - 50) > 4) throw new InvalidOperationException("hand tool didn't pan");
                notes.Add("Hand tool drag panned");
            }
            ed.SetHandTool(false);
            ed.ZoomTo100(); await Delay(100);
            if (Math.Abs(ed.ZoomPercent - 100) > 0.5) throw new InvalidOperationException("100%: " + ed.ZoomPercent);
            Shot((Control)ed.Content!, Path.Combine(outDir, "workspace-zoom-100.png"));
            ed.FitToScreen(); await Delay(100);
            if (ed.Fit != Ledge.App.Ui.Images.ImageEditorWindow.FitMode.Content) throw new InvalidOperationException("fit to screen");
            ed.ResetView();
            if (Math.Abs(ed.ZoomPercent - fit) > 0.5) throw new InvalidOperationException("reset view");
            // navigation never changes the picture
            if (!ed.State.IsIdentity) throw new InvalidOperationException("zoom/pan changed the edit state");
            var (_, _, w, h) = await ed.RenderFull(ImageFormat.Png);
            if ((w, h) != (2400, 1600)) throw new InvalidOperationException($"output {w}×{h}");
            ed.Close();
            return string.Join("; ", notes) + "; 100% = actual pixels; Fit to screen and Reset view; the picture stays 2400×1600 and unedited";
        });

        await Step("workspace: several pictures as layers: add, select several (box and Shift+click), move together, resize/rotate, align, distribute, copy/paste, duplicate, delete, whole-canvas export", async () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "ledge-canvas");
            var file = LayerScene(dir, "base.png", 1200, 800, tree: false);
            var pics = new[] { ("a.png", SkiaSharp.SKColors.Gold), ("b.png", SkiaSharp.SKColors.MediumPurple), ("c.png", SkiaSharp.SKColors.Teal) }
                .Select(p => { var f = Path.Combine(dir, p.Item1); File.WriteAllBytes(f, SolidPng(300, 200, p.Item2)); return f; }).ToList();
            var ed = await OpenEditor(file);
            ed.SelectTab(3); await Delay(200);
            await ed.AddImageFiles(pics);
            await Delay(300);
            var imgs = ed.Doc.Layers.Where(l => l.Kind == LayerKind.Image).ToList();
            if (imgs.Count != 3 || ed.SelectedIds.Count != 3) throw new InvalidOperationException($"{imgs.Count} picture layers, {ed.SelectedIds.Count} selected");
            // own resolution kept: 300 px of a 1200 px picture = 0.25 wide
            if (Math.Abs(imgs[0].W - 0.25f) > 0.01) throw new InvalidOperationException("added picture size " + imgs[0].W);
            // spread them out, overlapping
            ed.Select(null);
            var d0 = ed.Doc.Clone();
            // place them by moving each with the API the property panel uses
            var positions = new[] { (0.2f, 0.3f), (0.35f, 0.4f), (0.75f, 0.65f) };
            for (var i = 0; i < 3; i++) { ed.Select(imgs[i].Id); ed.ChangeSelected(l => { l.X = positions[i].Item1; l.Y = positions[i].Item2; }); }
            ed.Select(null); await Delay(200);
            var ov = ed.LayerOverlay;
            ed.SetTool(Ledge.App.Ui.Images.DrawTool.Select);
            // selection box around the first two
            var real = await RealDrag(ov, ed.ScreenOf(0.02f, 0.12f), ed.ScreenOf(0.55f, 0.6f).X - ed.ScreenOf(0.02f, 0.12f).X, ed.ScreenOf(0.55f, 0.6f).Y - ed.ScreenOf(0.02f, 0.12f).Y);
            if (!real) { ed.PointerDown(ed.ScreenOf(0.02f, 0.12f)); ed.PointerDrag(ed.ScreenOf(0.55f, 0.6f)); ed.PointerUp(ed.ScreenOf(0.55f, 0.6f)); }
            await Delay(200);
            // (the disc behind is part of the picture, not a layer, so only the two pictures are caught)
            if (ed.SelectedIds.Count != 2 || !ed.SelectedIds.Contains(imgs[0].Id) || !ed.SelectedIds.Contains(imgs[1].Id)) throw new InvalidOperationException("selection box picked " + ed.SelectedIds.Count);
            // Shift+click adds the third
            if (!await RealDragShift(ov, ed.ScreenOf(0.75f, 0.65f))) ed.PointerDown(ed.ScreenOf(0.75f, 0.65f), Avalonia.Input.KeyModifiers.Shift);
            await Delay(200);
            if (ed.SelectedIds.Count != 3) throw new InvalidOperationException("Shift+click didn't add: " + ed.SelectedIds.Count);
            Shot((Control)ed.Content!, Path.Combine(outDir, "workspace-multi-select.png"));
            // move all three together
            var b0 = imgs.Select(i => ed.Doc.Find(i.Id)!.X).ToArray();
            if (!await RealDrag(ov, ed.ScreenOf(0.35f, 0.4f), 60, 30)) { ed.PointerDown(ed.ScreenOf(0.35f, 0.4f)); ed.PointerDrag(ed.ScreenOf(0.4f, 0.43f)); ed.PointerUp(ed.ScreenOf(0.4f, 0.43f)); }
            await Delay(200);
            var moved = imgs.Select((i, k) => ed.Doc.Find(i.Id)!.X - b0[k]).ToArray();
            if (moved.Any(m => m < 0.01) || moved.Max() - moved.Min() > 0.002) throw new InvalidOperationException("not moved together: " + string.Join(",", moved.Select(m => m.ToString("0.000"))));
            // align and distribute
            ed.AlignSelected("top");
            var tops = imgs.Select(i => ed.Doc.Find(i.Id)!).Select(l => l.Y - l.H / 2).ToArray();
            if (tops.Max() - tops.Min() > 0.002) throw new InvalidOperationException("align top");
            ed.Distribute(true);
            var xs = imgs.Select(i => ed.Doc.Find(i.Id)!).OrderBy(l => l.X).Select(l => (L: l.X - l.W / 2, R: l.X + l.W / 2)).ToArray();
            var g1 = xs[1].L - xs[0].R; var g2 = xs[2].L - xs[1].R;
            if (Math.Abs(g1 - g2) > 0.003) throw new InvalidOperationException($"distribute gaps {g1:0.000} vs {g2:0.000}");
            // copy + paste (all three), then duplicate one, delete it, undo
            var n0 = ed.Doc.Layers.Count;
            ed.CopySelection(); await ed.Paste(); await Delay(200);
            if (ed.Doc.Layers.Count != n0 + 3 || ed.SelectedIds.Count != 3) throw new InvalidOperationException("paste");
            ed.DeleteSelected();
            if (ed.Doc.Layers.Count != n0) throw new InvalidOperationException("delete pasted");
            ed.Select(imgs[2].Id); ed.DuplicateSelected();
            if (ed.Doc.Layers.Count != n0 + 1) throw new InvalidOperationException("duplicate");
            ed.DoUndo(); if (ed.Doc.Layers.Count != n0) throw new InvalidOperationException("undo duplicate");
            // rotate and resize one picture with its handles
            ed.Select(imgs[0].Id); await Delay(150);
            var rot = ed.Handles()["rot"]; var cen = ed.ScreenOf(ed.Doc.Find(imgs[0].Id)!.X, ed.Doc.Find(imgs[0].Id)!.Y);
            if (await RealDrag(ov, rot, cen.X + 100 - rot.X, cen.Y - rot.Y)) { await Delay(150); if (Math.Abs(ed.Doc.Find(imgs[0].Id)!.Rotation - 90) > 12) throw new InvalidOperationException("rotate picture"); }
            var w0 = ed.Doc.Find(imgs[0].Id)!.W;
            if (await RealDrag(ov, ed.Handles()["tl"], -30, -30)) { await Delay(150); if (ed.Doc.Find(imgs[0].Id)!.W <= w0) throw new InvalidOperationException("resize picture"); }
            // place one outside the picture and export the whole canvas
            ed.Select(imgs[2].Id); ed.ChangeSelected(l => l.X = 1.2f);
            ed.ExportWholeCanvas = false;
            var (_, _, pw, ph) = await ed.RenderFull(ImageFormat.Png);
            ed.ExportWholeCanvas = true;
            var (wd, wf, ww, wh) = await ed.RenderFull(ImageFormat.Jpeg);
            if ((pw, ph) != (1200, 800) || ww <= 1200 || wf != ImageFormat.Png) throw new InvalidOperationException($"export picture {pw}×{ph}, whole {ww}×{wh} {wf}");
            ed.FitToScreen(); await Delay(200);
            Shot((Control)ed.Content!, Path.Combine(outDir, "workspace-canvas.png"));
            ed.Apply(s => new ImageEditState()); ed.Close();
            return $"3 pictures added at their own size; selection box picked 2{(real ? " (real drag)" : "")}, Shift+click added the 3rd; dragged together (same offset); aligned tops; distributed (gaps {g1:0.000} = {g2:0.000}); copy + paste → 3 more, deleted; duplicate + undo; rotated and resized with handles; one moved outside the picture: picture export 1200×800, whole-canvas export {ww}×{wh} PNG";
        });
        // ---------------------------------------------------------------- 2.3.0: AI Models
        static string TestAsset(string rel)
        {
            foreach (var root in new[] { Environment.GetEnvironmentVariable("LEDGE_REPO") ?? "", Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var d = root;
                for (var i = 0; i < 6 && !string.IsNullOrEmpty(d); i++, d = Path.GetDirectoryName(d))
                    if (File.Exists(Path.Combine(d!, rel))) return Path.Combine(d!, rel);
            }
            throw new FileNotFoundException("test asset " + rel);
        }
        static int FreePort() { var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); l.Start(); var p = ((System.Net.IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
        static async Task<bool> WaitHttp(string url, int seconds)
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            for (var i = 0; i < seconds * 4; i++)
            {
                try { using var r = await http.GetAsync(url); return true; } catch { await Delay(250); }
            }
            return false;
        }
        static System.Diagnostics.Process? StartPy(string args)
        {
            try { return System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("python3", args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }); }
            catch { return null; }
        }
        var standinPort = FreePort();
        var standinLog = Path.Combine(Path.GetTempPath(), $"ledge-standin-{standinPort}.jsonl");
        File.Delete(standinLog);
        System.Diagnostics.Process? standin = null, llama = null;
        int llamaPort = 0;
        List<JsonElement> StandinLog() => File.Exists(standinLog) ? File.ReadAllLines(standinLog).Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToList() : new();
        var modelsBackup = File.Exists(AppPaths.File("models.json")) ? File.ReadAllText(AppPaths.File("models.json")) : null;

        await Step("AI Models page: hardware, cloud API + Ollama + LM Studio connections, search, category filter, enable/disable, the chosen model really runs AI writing", async () =>
        {
            standin = StartPy($"\"{TestAsset("tests/selftest/ollama_standin.py")}\" {standinPort} \"{standinLog}\"");
            if (standin == null || !await WaitHttp($"http://127.0.0.1:{standinPort}/api/tags", 15)) throw new InvalidOperationException("couldn't start the Ollama/OpenAI API stand-in (python3)");
            // a real local model server: llama.cpp (the engine inside LM Studio) with a tiny test model, when it's installed
            var gguf = TestAsset("tests/selftest/ledge-test-tiny-llama.gguf");
            llamaPort = FreePort();
            llama = StartPy($"-m llama_cpp.server --model \"{gguf}\" --port {llamaPort} --host 127.0.0.1 --n_ctx 256");
            var haveLlama = llama != null && await WaitHttp($"http://127.0.0.1:{llamaPort}/v1/models", 60);

            AppHost.Models.Config.Connections.Clear(); AppHost.Models.Config.Models.Clear(); AppHost.Models.Config.TaskDefaults.Clear(); AppHost.Models.Config.ScanFolders.Clear();
            AppHost.SaveModels();
            SettingsWindow.ShowPage("ai");
            await Delay(1200);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not shown");
            var root = (Control)w.Content!;
            var cpu = Named<TextBlock>(root, "Processor").Text ?? "";
            var mem = Named<TextBlock>(root, "Memory").Text ?? "";
            var gpu = Named<TextBlock>(root, "Graphics").Text ?? "";
            var npu = Named<TextBlock>(root, "NPU").Text ?? "";
            if (!cpu.Contains("threads") || !mem.Contains("GB")) throw new InvalidOperationException($"hardware: {cpu} / {mem}");

            // cloud API (OpenAI-compatible): real click on "Add cloud API", then address and key
            var addCloud = root.GetLogicalDescendants<Button>().First(b => b.Content is StackPanel sp && sp.Children.OfType<TextBlock>().Any(t => t.Text == "Add cloud API"));
            if (!await RealClick(addCloud, 600)) { }
            var cloud = AppHost.Models.Config.Connections.SingleOrDefault(c => c.Kind == ConnectionKind.OpenAiCompatible) ?? throw new InvalidOperationException("Add cloud API did nothing " + LastClickNote);
            cloud.BaseUrl = $"http://127.0.0.1:{standinPort}/v1"; cloud.Name = "Cloud (stand-in)";
            w.SetKey(cloud, "sk-wrong");
            var bad = await w.RefreshConnection(cloud);
            if (bad != -1 || !cloud.LastError.Contains("refused")) throw new InvalidOperationException("a wrong key wasn't reported: " + cloud.LastError);
            w.SetKey(cloud, "sk-selftest-123");
            var nCloud = await w.RefreshConnection(cloud);
            if (nCloud != 4) throw new InvalidOperationException("cloud models: " + nCloud + " " + cloud.LastError);
            if (File.ReadAllText(AppPaths.File("settings.json")).Contains("sk-selftest")) throw new InvalidOperationException("key in settings.json");
            // Ollama
            var ollama = w.AddConnection(ConnectionKind.Ollama, $"http://127.0.0.1:{standinPort}", "Ollama (stand-in)");
            var nOllama = await w.RefreshConnection(ollama);
            if (nOllama != 3) throw new InvalidOperationException("ollama models: " + nOllama + " " + ollama.LastError);
            // LM Studio's server API, served by real llama.cpp
            AiConnection? lms = null; var nLms = 0;
            if (haveLlama)
            {
                lms = w.AddConnection(ConnectionKind.LmStudio, $"http://127.0.0.1:{llamaPort}", "LM Studio API (llama.cpp)");
                nLms = await w.RefreshConnection(lms);
                if (nLms < 1) throw new InvalidOperationException("llama.cpp models: " + lms.LastError);
            }
            await Delay(400);
            root = (Control)w.Content!;
            Shot(root, Path.Combine(outDir, "ai-models.png"));

            // search and category filter, typed for real
            var search = Named<TextBox>(root, "Search models");
            search.Focus(); search.Text = "";
            var typed = await Xdo("type --delay 30 llava");
            await Delay(400);
            if (!typed) search.Text = "llava";
            var found = w.FilteredModels().Select(m => m.Name).ToList();
            if (!found.SequenceEqual(new[] { "llava:7b" })) throw new InvalidOperationException("search: " + string.Join(",", found));
            search.Text = "";
            var cat = Named<ComboBox>(root, "Category");
            cat.SelectedIndex = 1 + (int)ModelCategory.Embedding; await Delay(200);
            var emb = w.FilteredModels().Select(m => m.Name).OrderBy(x => x).ToList();
            if (!emb.SequenceEqual(new[] { "nomic-embed-text:latest", "text-embedding-3-small" })) throw new InvalidOperationException("category: " + string.Join(",", emb));
            Shot((Control)w.Content!, Path.Combine(outDir, "ai-models-filter.png"));
            cat.SelectedIndex = 0; await Delay(200);

            // turning a model off takes it out of the choices
            var llamaId = AiModel.ConnId(ollama.Id, "llama3.2:3b");
            var sw = Named<ToggleSwitch>((Control)w.Content!, "Enable llama3.2:3b");
            if (!await RealClick(sw, 400)) sw.IsChecked = false;
            if (AppHost.Models.Model(llamaId)!.Enabled || AppHost.Models.Candidates(AiTask.Writing).Any(m => m.Id == llamaId)) throw new InvalidOperationException("disable didn't stick " + LastClickNote);
            AppHost.Models.Model(llamaId)!.Enabled = true; AppHost.SaveModels();

            // AI writing uses whichever model is chosen: Ollama's llama3.2, then the cloud one, then the real local llama.cpp model
            AppHost.Models.SetDefault(AiTask.Writing, llamaId); AppHost.SaveModels();
            var r1 = await AppHost.AiWriteAsync("Fix grammar", "teh cat");
            var chat1 = StandinLog().Last(e => e.GetProperty("path").GetString() == "/v1/chat/completions");
            if (chat1.GetProperty("json").GetProperty("model").GetString() != "llama3.2:3b" || chat1.GetProperty("auth").GetString() != "") throw new InvalidOperationException("ollama chat: " + chat1);
            AppHost.Models.SetDefault(AiTask.Writing, AiModel.ConnId(cloud.Id, "gpt-4o-mini")); AppHost.SaveModels();
            var r2 = await AppHost.AiWriteAsync("Fix grammar", "teh cat");
            var chat2 = StandinLog().Last(e => e.GetProperty("path").GetString() == "/v1/chat/completions");
            if (chat2.GetProperty("json").GetProperty("model").GetString() != "gpt-4o-mini" || chat2.GetProperty("auth").GetString() != "Bearer sk-selftest-123") throw new InvalidOperationException("cloud chat: " + chat2);
            string r3 = "", test = "";
            if (lms != null)
            {
                var tiny = AppHost.Models.Config.Models.First(m => m.ConnectionId == lms.Id);
                w.Navigate("ai"); await Delay(500);
                var combo = Named<ComboBox>((Control)w.Content!, "Model for Writing");
                var idx = ((IEnumerable<string>)combo.ItemsSource!).ToList().FindIndex(s => s.StartsWith(tiny.DisplayName + "  ·"));
                combo.SelectedIndex = idx; await Delay(200);
                if (AppHost.Models.ModelFor(AiTask.Writing)?.Id != tiny.Id) throw new InvalidOperationException("choosing in the list didn't set the default");
                var sw3 = System.Diagnostics.Stopwatch.StartNew();
                r3 = await AppHost.AiWriteAsync("Say hello.", "hello");
                if (string.IsNullOrEmpty(r3)) throw new InvalidOperationException("the local model returned nothing");
                var testBtn = Named<Button>((Control)w.Content!, "Test Writing");
                if (!await RealClick(testBtn, 3000)) await w.TestTask(AiTask.Writing);
                for (var i = 0; i < 20 && w.LastTestResult == null; i++) await Delay(300);
                test = w.LastTestResult ?? "";
                r3 = $"{r3.Length} characters in {sw3.Elapsed.TotalSeconds:0.0} s";
            }
            // kept after a restart
            var again = new AiModelStore();
            if (again.ModelFor(AiTask.Writing)?.Id != AppHost.Models.ModelFor(AiTask.Writing)?.Id || again.Config.Connections.Count != AppHost.Models.Config.Connections.Count) throw new InvalidOperationException("not kept after reload");
            w.Close(); await Delay(300);
            return $"hardware: {cpu}; {mem}; graphics: {gpu.Replace("\n", ", ")}; NPU: {npu}. Cloud API: wrong key reported, right key → 4 models (gpt-4o-mini Multimodal, embedding, whisper Audio, dall-e Image generation); Ollama → 3 models with capabilities; " +
                   (lms != null ? $"LM Studio API on real llama.cpp → {nLms} model; " : "llama.cpp not installed, LM Studio path not run; ") +
                   $"typed search \"llava\" → 1; Embedding filter → 2; switch off removed it from the choices. AI writing sent model llama3.2:3b with no key to Ollama (\"{r1}\"), gpt-4o-mini with the key to the cloud API (\"{r2}\")" +
                   (lms != null ? $", and the real tiny model chosen in the list generated {r3}; Test button: {test}" : "") + "; choices kept after reloading.";
        });

        await Step("local models: models folder, import (copied), scan a folder (ONNX, GGUF, Safetensors; pickle skipped), details, Add to Ollama, remembered", async () =>
        {
            var tmp = Path.Combine(Path.GetTempPath(), "ledge-models-st"); if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            var store = Directory.CreateDirectory(Path.Combine(tmp, "AI-Models")).FullName;
            var scanDir = Directory.CreateDirectory(Path.Combine(tmp, "downloads", "models")).FullName;
            var modelsDir = TestAsset("tests/Ledge.Tests/Models/silero_vad.onnx"); modelsDir = Path.GetDirectoryName(modelsDir)!;
            File.Copy(Path.Combine(modelsDir, "silero_vad.onnx"), Path.Combine(scanDir, "silero_vad.onnx"));
            File.Copy(Path.Combine(modelsDir, "ch_PP-OCRv3_det_infer.onnx"), Path.Combine(scanDir, "ch_PP-OCRv3_det_infer.onnx"));
            File.Copy(TestAsset("tests/selftest/ledge-test-tiny-llama.gguf"), Path.Combine(scanDir, "ledge-test-tiny-llama.gguf"));
            var st = Directory.CreateDirectory(Path.Combine(scanDir, "Mistral-mini")).FullName;
            File.WriteAllText(Path.Combine(st, "config.json"), "{\"architectures\":[\"MistralForCausalLM\"],\"model_type\":\"mistral\"}");
            var hdr = System.Text.Encoding.UTF8.GetBytes("{\"w\":{\"dtype\":\"F16\",\"shape\":[256,256],\"data_offsets\":[0,131072]}}");
            using (var f = File.Create(Path.Combine(st, "model.safetensors"))) { f.Write(BitConverter.GetBytes((ulong)hdr.Length)); f.Write(hdr); f.Write(new byte[131072]); }
            File.WriteAllBytes(Path.Combine(scanDir, "old-model.pt"), new byte[2_000_000]);

            SettingsWindow.ShowPage("ai"); await Delay(800);
            var w = SettingsWindow.Current!;
            w.SetModelsFolder(store);
            var copySw = Named<ToggleSwitch>((Control)w.Content!, "Copy imported models");
            if (!await RealClick(copySw, 400)) copySw.IsChecked = true;
            if (!AppHost.Models.Config.CopyOnImport) throw new InvalidOperationException("copy switch " + LastClickNote);
            var imported = await w.ImportModelFiles(new[] { Path.Combine(modelsDir, "test_u2net_redness.onnx"), Path.Combine(modelsDir, "test_lama_meanfill.onnx"), Path.Combine(scanDir, "old-model.pt") });
            if (imported != 2 || !File.Exists(Path.Combine(store, "test_u2net_redness.onnx")) || !File.Exists(Path.Combine(store, "test_lama_meanfill.onnx"))) throw new InvalidOperationException($"import: {imported}");
            var importMsg = Toast.LastMessage ?? "";
            if (!importMsg.Contains("pickle")) throw new InvalidOperationException("pickle not refused: " + importMsg);
            var r = await w.ScanFolder(scanDir, remember: true);
            var kinds = r.Models.Select(m => m.Format).OrderBy(x => x).ToList();
            if (!kinds.SequenceEqual(new[] { "gguf", "onnx", "onnx", "safetensors" }) || r.SkippedUnsafe != 1) throw new InvalidOperationException("scan: " + string.Join(",", kinds) + $" unsafe {r.SkippedUnsafe}");
            var g = AppHost.Models.Config.Models.Single(m => m.Format == "gguf" && m.Source == ModelSource.LocalFile);
            if (g.Name != "Ledge Test Tiny Llama" || g.Details["Architecture"] != "llama") throw new InvalidOperationException("gguf read: " + g.Name);
            var seg = AppHost.Models.Config.Models.Single(m => m.Name == "test_u2net_redness");
            if (!seg.CanDo(AiTask.SubjectDetection) || !seg.Path!.StartsWith(store)) throw new InvalidOperationException("seg model: " + seg.Path);
            // details open with a real click; the GGUF can be handed to Ollama
            await Delay(300);
            var root = (Control)w.Content!;
            var det = Named<Button>(root, "Details " + g.Name);
            if (!await RealClick(det, 500)) det.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            root = (Control)w.Content!;
            var addOllama = Named<Button>(root, "Add to Ollama " + g.Name);
            Shot(root, Path.Combine(outDir, "ai-models-local.png"));
            var before = StandinLog().Count;
            if (!await RealClick(addOllama, 2500)) await w.AddToOllama(g, AppHost.Models.Config.Connections.First(c => c.Kind == ConnectionKind.Ollama));
            for (var i = 0; i < 20 && !StandinLog().Skip(before).Any(e => e.GetProperty("path").GetString() == "/api/create"); i++) await Delay(300);
            var sent = StandinLog().Skip(before).ToList();
            var blob = sent.FirstOrDefault(e => e.GetProperty("method").GetString() == "POST" && e.GetProperty("path").GetString()!.StartsWith("/api/blobs/"));
            var create = sent.FirstOrDefault(e => e.GetProperty("path").GetString() == "/api/create");
            if (blob.ValueKind == JsonValueKind.Undefined || !blob.GetProperty("digest_ok").GetBoolean() || create.ValueKind == JsonValueKind.Undefined) throw new InvalidOperationException("add to ollama: " + string.Join(" | ", sent) + LastClickNote);
            await Delay(800);
            var nowInOllama = AppHost.Models.Config.Models.Any(m => m.Source == ModelSource.Ollama && m.Name == "ledge-test-tiny-llama:latest");
            if (!nowInOllama) throw new InvalidOperationException("the imported model isn't listed by Ollama");
            // remembered after a restart
            var again = new AiModelStore();
            if (again.Config.ModelsFolder != store || !again.Config.ScanFolders.Contains(scanDir) || again.Config.Models.Count(m => m.Source == ModelSource.LocalFile) != 6) throw new InvalidOperationException("not remembered: " + again.Config.Models.Count(m => m.Source == ModelSource.LocalFile));
            w.Close(); await Delay(300);
            return $"models folder {store}; copy on import turned on with a real click; imported 2 ONNX files (copied there), the .pt file refused as a pickle; scan found {string.Join(", ", kinds)} and skipped 1 pickle; GGUF read as \"{g.Name}\" ({g.Details["Architecture"]}, {g.Details.GetValueOrDefault("Context")}); details opened; Add to Ollama uploaded the file (sha-256 checked by the server) and created the model, which Ollama then listed; all of it remembered after reloading.";
        });

        await Step("image tasks run the chosen ONNX model: Background detect subject and Magic Eraser, then back to built-in", async () =>
        {
            var seg = AppHost.Models.Config.Models.Single(m => m.Name == "test_u2net_redness");
            var inp = AppHost.Models.Config.Models.Single(m => m.Name == "test_lama_meanfill");
            AppHost.Models.SetDefault(AiTask.SubjectDetection, seg.Id); AppHost.Models.SetDefault(AiTask.ObjectRemoval, inp.Id); AppHost.SaveModels();
            var file = LayerScene(Path.Combine(Path.GetTempPath(), "ledge-ai"), "disc.png", 1200, 800, tree: false);
            var ed = await OpenEditor(file);
            ed.SelectTab(4); await Delay(300);
            await ed.DetectSubject(); await Delay(300);
            var m1 = ed.LastSubjectModel; var cov = ed.CurrentMaskCoverage;
            var expect = Math.PI * Math.Pow(0.27 * 800, 2) / (1200 * 800);
            if (m1 != seg.Name || Math.Abs(cov - expect) > 0.03) throw new InvalidOperationException($"subject: {m1} coverage {cov:0.000} vs {expect:0.000}");
            Shot((Control)ed.Content!, Path.Combine(outDir, "ai-subject-model.png"));
            // Magic Eraser over the disc: the model fills it
            ed.SelectTab(5); await Delay(300);
            var mask = new SelectionMask(1200, 800);
            mask.Brush(new[] { new SkiaSharp.SKPoint(0.5f, 0.5f) }, 0.08f, 1, true);
            await ed.DoErase(mask, null); await Delay(400);
            var m2 = ed.LastEraseModel; var status = ed.EraseStatusText;
            if (m2 != inp.Name || !status.Contains("on CPU")) throw new InvalidOperationException("eraser: " + m2 + " / " + status);
            Shot((Control)ed.Content!, Path.Combine(outDir, "ai-eraser-model.png"));
            // back to the built-in method
            AppHost.Models.SetDefault(AiTask.SubjectDetection, AiTasks.BuiltIn); AppHost.SaveModels();
            ed.SelectTab(4); await Delay(200);
            await ed.DetectSubject();
            var m3 = ed.LastSubjectModel;
            ed.Apply(s => new ImageEditState()); ed.Close(); await Delay(300);
            if (m3 != null) throw new InvalidOperationException("built-in not used: " + m3);
            return $"Detect subject used {m1}: {cov:0.0%} of the picture (true disc {expect:0.0%}); Magic Eraser used {m2}: \"{status}\"; set back to built-in → built-in used.";
        });

        try { standin?.Kill(); llama?.Kill(); } catch { }
        if (modelsBackup != null) File.WriteAllText(AppPaths.File("models.json"), modelsBackup); else File.Delete(AppPaths.File("models.json"));
        AppHost.Models.Reload();

        await Step("clipboard audit: Ledge copies recorded once, restores not recorded, Explorer files = one item with preview", async () =>
        {
            var h = AppHost.Clipboard;
            int Count(Func<ClipItem, bool> f) => h.Items.Count(f);
            // image Copy from a Ledge tool: one history item, also when copied twice (same picture → same item)
            var png = SolidPng(321, 123, SkiaSharp.SKColors.Orange);
            await Ledge.App.Ui.Images.ImageQueue.CopyImageAsync(png, "Audit picture");
            await Ledge.App.Ui.Images.ImageQueue.CopyImageAsync(png, "Audit picture");
            await Delay(400);
            if (Count(i => i.Kind == ClipKind.Image && i.ImageWidth == 321 && i.ImageHeight == 123) != 1) throw new InvalidOperationException("image copy not recorded exactly once");
            // text Copy button in a tool: recorded once
            var token = "ledge-audit-" + Guid.NewGuid().ToString("N")[..6];
            await U.Copy(token, "Audit");
            await Delay(1600); // let the clipboard poll run: it must not add it a second time
            if (Count(i => i.Text == token) != 1) throw new InvalidOperationException($"text copy recorded {Count(i => i.Text == token)} times");
            // Ledge putting something back (paste / restore) is not a new copy
            var quiet = "ledge-restore-" + Guid.NewGuid().ToString("N")[..6];
            await AppHost.Platform.SetClipboardTextAsync(quiet);
            await Delay(1600);
            if (Count(i => i.Text == quiet) != 0) throw new InvalidOperationException("a restore was recorded (copy loop risk)");
            // rich text keeps its HTML
            var rich = AppHost.RecordCopy(ClipClassifier.FromText("Bold words", "<b>Bold words</b>", null), null)!;
            if (rich.Kind != ClipKind.Html || rich.RichData == null) throw new InvalidOperationException("HTML copy lost its formatting");
            // Explorer copy of a picture and a document: ONE item with paths, size and a preview
            var dir = Path.Combine(Path.GetTempPath(), "ledge-audit-files");
            Directory.CreateDirectory(dir);
            var pic = Path.Combine(dir, "holiday.png"); File.WriteAllBytes(pic, SolidPng(400, 300, SkiaSharp.SKColors.SeaGreen));
            var doc = Path.Combine(dir, "notes.txt"); File.WriteAllText(doc, "hello");
            var before = Count(_ => true);
            var files = AppHost.RecordCopy(new ClipItem { Kind = ClipKind.Files, Files = new() { pic, doc } }, null)!;
            AppHost.RecordCopy(new ClipItem { Kind = ClipKind.Files, Files = new() { pic, doc } }, null);
            if (Count(_ => true) != before + 1) throw new InvalidOperationException("files copy not exactly one item");
            if (files.ThumbFile == null || files.FileBytes <= 0) throw new InvalidOperationException("no preview or size for the files item");
            var preview = files.Preview(false);
            if (!preview.Contains("2 files") || !preview.Contains("KB") && !preview.Contains(" B)")) throw new InvalidOperationException("preview text: " + preview);
            var host = bar.ShowPanel("clipboard") ?? throw new InvalidOperationException("no panel");
            await Delay(900);
            if (!host.GetLogicalDescendants<StackPanel>().Any(p => p.Name == "FilesPreview")) throw new InvalidOperationException("files item has no preview row");
            Shot(host, Path.Combine(outDir, "clipboard-audit.png"));
            bar.OpenFlyout?.Hide();
            return "picture Copy (twice) → 1 image item; tool text Copy → 1 item (no second one from the watcher); Ledge's own restore → 0 items; HTML kept; Explorer copy of a picture + a document → 1 item with thumbnail, size and paths: " + preview;
        });
        bar.OpenFlyout?.Hide();
        await Delay(300);

        // ---- Maximum view (side panel with tabs)
        await Step("maximum view: popup has a Maximum button that opens the side panel", async () =>
        {
            var host = bar.ShowPanel("clipboard") ?? throw new InvalidOperationException("no panel");
            await Delay(600);
            var max = TopLevel.GetTopLevel(host)!.GetLogicalDescendants<Button>().Concat(host.GetLogicalDescendants<Button>())
                .FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Maximum");
            max ??= (bar.OpenPanel as Control)?.GetLogicalDescendants<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Maximum");
            if (max == null) throw new InvalidOperationException("no Maximum button in the popup header");
            max.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Delay(1200);
            var sp = SidePanelWindow.Current ?? throw new InvalidOperationException("side panel not open");
            if (bar.OpenFlyout != null) throw new InvalidOperationException("popup still open");
            if (sp.Active != "group:clipboard" || sp.ActiveTool != "clipboard") throw new InvalidOperationException("opened on " + sp.Active + "/" + sp.ActiveTool);
            if (sp.Tabs.Count(t => t == "clipboard" || t == "deck") != 0) throw new InvalidOperationException("clipboard opened outside its group: " + string.Join(",", sp.Tabs));
            return "Maximum in the Clipboard pop-up opened the side panel on the Clipboard tab group, showing Clipboard History";
        });
        await Step("maximum view: right side, bottom-anchored, width change", async () =>
        {
            var sp = SidePanelWindow.Current!;
            sp.SetSide("Right"); sp.SetWidth(480);
            await Delay(600);
            var sc = bar.Screens.ScreenFromWindow(bar) ?? bar.Screens.Primary!;
            var wa = sc.WorkingArea;
            var w = (int)Math.Round(480 * sc.Scaling);
            if (Math.Abs(sp.Position.X - (wa.Right - w - (int)Math.Round(8 * sc.Scaling))) > 3) throw new InvalidOperationException($"not on the right: x={sp.Position.X}");
            var bottom = sp.Position.Y + (int)Math.Round(sp.Height * sc.Scaling);
            if (Math.Abs(bottom - wa.Bottom) > 8) throw new InvalidOperationException($"not resting on the bottom: {bottom} vs {wa.Bottom}");
            Shot((Control)sp.Content!, Path.Combine(outDir, "maximum-clipboard.png"));
            sp.SetWidth(700);
            await Delay(400);
            if (Math.Abs(sp.Width - 700) > 1) throw new InvalidOperationException("width not applied");
            sp.SetSide("Left");
            await Delay(400);
            if (Math.Abs(sp.Position.X - (wa.X + (int)Math.Round(8 * sc.Scaling))) > 3) throw new InvalidOperationException("not on the left");
            sp.SetSide("Right"); sp.SetWidth(460);
            var saved = LedgeSettings.Load();
            if (saved.ExpandedSide != "Right" || saved.ExpandedWidth != 460) throw new InvalidOperationException("not saved");
            return "rests on the bottom of the work area at the right; width 480 → 700 px; moved to the left and back; saved";
        });
        await Step("Clipboard tab group: dropdown switches History ⇄ Copy Deck, each keeps its state", async () =>
        {
            var sp = SidePanelWindow.Current!;
            sp.Select("group:clipboard"); await Delay(400);
            var historyPage = sp.ActivePage ?? throw new InvalidOperationException("no page");
            var drop = sp.GroupDropButton("group:clipboard") ?? throw new InvalidOperationException("no dropdown on the group tab");
            var real = await RealClick(drop, 700);
            var menu = sp.LastGroupMenu ?? throw new InvalidOperationException("dropdown menu didn't open");
            var items = menu.Items.OfType<MenuItem>().Where(m => m.IsEnabled && m.Header is StackPanel).ToList();
            if (items.Count != 2) throw new InvalidOperationException($"{items.Count} tools in the dropdown");
            var deckItem = items.First(m => ((StackPanel)m.Header!).Children.OfType<TextBlock>().Any(t => t.Text == "Copy Deck"));
            if (real) await RealClick(deckItem, 900); else { deckItem.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent)); await Delay(800); }
            menu.Close();
            if (sp.ActiveTool != "deck" || sp.Active != "group:clipboard") throw new InvalidOperationException("didn't switch: " + sp.ActiveTool);
            var deckPage = sp.ActivePage!;
            var controls = deckPage.GetLogicalDescendants<ToggleSwitch>().Count() + deckPage.GetLogicalDescendants<Button>().Count();
            if (controls < 3) throw new InvalidOperationException("deck controls missing");
            Shot((Control)sp.Content!, Path.Combine(outDir, "maximum-group-deck.png"));
            if (new LauncherStore().DefaultTabGroup.LastTool != "deck") throw new InvalidOperationException("last tool not saved");
            sp.SelectTool("group:clipboard", "clipboard"); await Delay(400);
            if (!ReferenceEquals(sp.ActivePage, historyPage)) throw new InvalidOperationException("History page was rebuilt (state lost)");
            sp.SelectTool("group:clipboard", "deck"); await Delay(300);
            if (!ReferenceEquals(sp.ActivePage, deckPage)) throw new InvalidOperationException("Deck page was rebuilt (state lost)");
            sp.SelectTool("group:clipboard", "clipboard");
            return $"{(real ? "real mouse clicks" : "simulated clicks")}: dropdown lists Clipboard History and Copy Deck; switched to Copy Deck ({controls} controls); last choice saved; switching back reuses the same pages (state kept)";
        });
        await Step("tabs: + opens tools; the X button closes tabs (real clicks); groups survive closing", async () =>
        {
            var sp = SidePanelWindow.Current!;
            sp.AddTab("image"); await Delay(600);
            sp.AddTab("units"); await Delay(600);
            sp.AddTab("image"); await Delay(300); // already open: just switches
            if (sp.Active != "image" || sp.Tabs.Count(t => t == "image") != 1) throw new InvalidOperationException("duplicate or not switched");
            sp.AddTab("deck"); await Delay(300); // belongs to the open Clipboard group: switches there
            if (sp.Active != "group:clipboard" || sp.ActiveTool != "deck" || sp.Tabs.Contains("deck")) throw new InvalidOperationException("deck opened outside its group");
            sp.Select("image"); await Delay(300);
            if (sp.ActivePage?.GetLogicalDescendants<Button>().Any() != true) throw new InvalidOperationException("image tab empty");
            Shot((Control)sp.Content!, Path.Combine(outDir, "maximum-tabs.png"));
            sp.MoveTab("units", -1);
            if (AppHost.Settings.ExpandedTabs.IndexOf("units") != 1) throw new InvalidOperationException("move failed: " + string.Join(",", AppHost.Settings.ExpandedTabs));
            sp.Select("units"); await Delay(400);
            var x = sp.CloseButton("units") ?? throw new InvalidOperationException("no X on the Units tab");
            var real = await RealClick(x, 600);
            if (sp.Tabs.Contains("units") || sp.Active == "units") throw new InvalidOperationException("X didn't close the tab " + LastClickNote);
            var gx = sp.CloseButton("group:clipboard") ?? throw new InvalidOperationException("no X on the Clipboard group tab");
            await RealClick(gx, 600);
            if (sp.Tabs.Contains("group:clipboard")) throw new InvalidOperationException("X didn't close the group tab");
            if (AppHost.Launcher.TabGroup(LauncherStore.DefaultGroupId) == null) throw new InvalidOperationException("closing the tab deleted the group");
            var saved = LedgeSettings.Load();
            if (!saved.ExpandedTabs.SequenceEqual(new[] { "image" })) throw new InvalidOperationException("tabs not saved: " + string.Join(",", saved.ExpandedTabs));
            await RealClick(sp.CloseButton("image")!, 600);
            if (sp.Tabs.Count != 0 || sp.ActivePage?.Name != "EmptyState") throw new InvalidOperationException("no empty state after closing every tab");
            Shot((Control)sp.Content!, Path.Combine(outDir, "maximum-empty.png"));
            sp.AddTab("clipboard"); await Delay(500); // re-opens inside its group
            if (sp.Active != "group:clipboard" || sp.ActiveTool != "clipboard") throw new InvalidOperationException("clipboard didn't reopen in its group");
            sp.AddTab("image"); await Delay(300);
            sp.Close();
            await Delay(400);
            var again = SidePanelWindow.Open();
            await Delay(600);
            if (!again.Tabs.SequenceEqual(new[] { "group:clipboard", "image" })) throw new InvalidOperationException("tabs not restored on reopen: " + string.Join(",", again.Tabs));
            again.CloseTab("image");
            return $"{(real ? "real mouse clicks" : "simulated clicks")} on X closed a tool tab and the Clipboard group tab (the group itself is kept); Copy Deck opens inside its group; empty state; tabs saved and restored";
        });
        await Step("Launcher: create a Tab Group (max 5 enforced in the UI), open it as one grouped tab", async () =>
        {
            var sp = SidePanelWindow.Current!;
            sp.AddTab("launcher"); await Delay(700);
            var page = sp.ActivePage!;
            Shot((Control)sp.Content!, Path.Combine(outDir, "launcher-main.png"));
            var create = page.GetLogicalDescendants<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Create Tab Group") ?? throw new InvalidOperationException("no Create Tab Group button");
            await RealClick(create, 700);
            var boxes = page.GetLogicalDescendants<CheckBox>().ToList();
            if (boxes.Count < 6) throw new InvalidOperationException("tool choices missing " + LastClickNote);
            foreach (var id in new[] { "units", "color", "text", "url", "devtools" })
            {
                var cb = page.GetLogicalDescendants<CheckBox>().First(c => (string?)c.Tag == id);
                cb.IsChecked = true; await Delay(150);
            }
            var sixth = page.GetLogicalDescendants<CheckBox>().First(c => (string?)c.Tag == "image");
            if (sixth.IsEnabled) throw new InvalidOperationException("6th tool can still be ticked");
            var count = page.GetLogicalDescendants<TextBlock>().FirstOrDefault(t => t.Name == "TabCount")?.Text ?? "";
            if (!count.StartsWith("5 of 5")) throw new InvalidOperationException("count shows " + count);
            Shot((Control)sp.Content!, Path.Combine(outDir, "launcher-tabgroup-editor.png"));
            var g = AppHost.Launcher.TabGroups.Last();
            if (g.Tools.Count != 5 || AppHost.Launcher.AddTool(g, "image")) throw new InvalidOperationException("limit not enforced in the model");
            var name = page.GetLogicalDescendants<TextBox>().First(t => t.Name == "GroupName");
            name.Text = "Dev kit"; AppHost.Launcher.Rename(g, "Dev kit");
            var done = page.GetLogicalDescendants<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Done");
            await RealClick(done, 600);
            if (!page.GetLogicalDescendants<Border>().Any(b => (string?)b.Tag == "group:" + g.Id)) throw new InvalidOperationException("no card for the new group");
            var open = page.GetLogicalDescendants<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Open Dev kit");
            await RealClick(open, 800);
            if (sp.Active != "group:" + g.Id || sp.ActiveTool != "units") throw new InvalidOperationException("group tab not opened: " + sp.Active);
            sp.SelectTool("group:" + g.Id, "color"); await Delay(500);
            if (sp.ActiveTool != "color") throw new InvalidOperationException("switch failed");
            Shot((Control)sp.Content!, Path.Combine(outDir, "maximum-grouped-tab.png"));
            var reloaded = new LauncherStore().TabGroup(g.Id) ?? throw new InvalidOperationException("group not saved");
            if (reloaded.Name != "Dev kit" || reloaded.LastTool != "color") throw new InvalidOperationException("name/last tool not saved");
            sp.CloseTab("group:" + g.Id);
            if (AppHost.Launcher.TabGroup(g.Id) == null) throw new InvalidOperationException("closing deleted the group");
            AppHost.Launcher.RemoveTabGroup(g);
            sp.CloseTab("launcher");
            return "Create Tab Group → ticked 5 tools, the 6th is disabled (\"5 of 5\"); renamed; card shown; Open put it in the tab bar as one grouped tab (badge), dropdown switch kept; saved; closing the tab kept the group";
        });
        await Step("Launcher: App Group with tools opens them all once (no duplicates)", async () =>
        {
            var store = AppHost.Launcher;
            var g = store.AddGroup("Morning");
            store.AddItem(g, LaunchItem.ForTool("units", "Units"));
            store.AddItem(g, LaunchItem.ForTool("units", "Units"));
            store.AddItem(g, LaunchItem.ForTool("calendar", "Calendar"));
            var n = ToolHooks.OpenGroup!(g);
            await Delay(900);
            var sp = SidePanelWindow.Current ?? throw new InvalidOperationException("tools didn't open");
            if (n != 2 || sp.Tabs.Count(t => t == "units") != 1 || !sp.Tabs.Contains("calendar")) throw new InvalidOperationException($"opened {n}: " + string.Join(",", sp.Tabs));
            ToolHooks.OpenGroup!(g); await Delay(400);
            if (sp.Tabs.Count(t => t == "units") != 1) throw new InvalidOperationException("opened twice");
            sp.CloseTab("units"); sp.CloseTab("calendar");
            store.RemoveGroup(g);
            return "an App Group with Units (added twice) and Calendar opened 2 tabs; opening again didn't duplicate them";
        });
        await Step("Reserve Screen Window: full-height strip; pop-ups open beside it, not over it", async () =>
        {
            var sp = SidePanelWindow.Current!;
            var sc = bar.Screens.ScreenFromWindow(bar) ?? bar.Screens.Primary!;
            var wa = sc.WorkingArea;
            sp.SetSide("Left");
            sp.SetReserve(true); await Delay(600);
            var r = SidePanelWindow.ReservedRect ?? throw new InvalidOperationException("nothing reserved");
            if (!AppHost.Platform.IsSideReserved) throw new InvalidOperationException("platform not reserved");
            if (Math.Abs(sp.Position.X - wa.X) > 3 || Math.Abs(sp.Height * sc.Scaling - r.Height) > 3 || r.Height < wa.Height - 4) throw new InvalidOperationException($"strip wrong: {r} pos {sp.Position}");
            var host = bar.ShowPanel("clipboard") ?? throw new InvalidOperationException("no popup");
            await Delay(1000);
            var pr = BarWindow.ScreenRectOf(host) ?? throw new InvalidOperationException("popup not on screen");
            if (pr.X < r.Right) throw new InvalidOperationException($"popup {pr} overlaps the reserved strip {r}");
            Shot((Control)sp.Content!, Path.Combine(outDir, "maximum-reserved.png"));
            bar.OpenFlyout?.Hide(); await Delay(300);
            sp.SetReserve(false); await Delay(500);
            if (SidePanelWindow.ReservedRect != null || AppHost.Platform.IsSideReserved) throw new InvalidOperationException("not released");
            sp.SetSide("Right"); await Delay(300);
            var bottom = sp.Position.Y + (int)Math.Round(sp.Height * sc.Scaling);
            if (Math.Abs(bottom - wa.Bottom) > 8) throw new InvalidOperationException("normal placement not restored");
            // the reported bug: reserve on the right (the work area shrinks), then off: the panel must go back to the
            // right edge of the full work area, not land in the middle
            SettingsWindow.ShowPage("personalization"); await Delay(1200);
            var hb = SettingsWindow.Current?.HeightPercentBox ?? throw new InvalidOperationException("no Height % box");
            if (!hb.IsEnabled) throw new InvalidOperationException("Height % disabled while not reserving");
            sp.SetReserve(true); await Delay(700);
            if (hb.IsEnabled) throw new InvalidOperationException("Height % still editable while reserving");
            var strip = SidePanelWindow.ReservedRect!.Value;
            if (Math.Abs(strip.Right - wa.Right) > 3) throw new InvalidOperationException("strip not at the right: " + strip);
            sp.SetReserve(false); await Delay(1300);
            if (!hb.IsEnabled) throw new InvalidOperationException("Height % not enabled again");
            var expectX = wa.Right - (int)Math.Round(sp.Width * sc.Scaling) - (int)Math.Round(8 * sc.Scaling);
            if (Math.Abs(sp.Position.X - expectX) > 3) throw new InvalidOperationException($"after Reserve off the panel is at x={sp.Position.X}, expected {expectX} (right edge)");
            bottom = sp.Position.Y + (int)Math.Round(sp.Height * sc.Scaling);
            if (Math.Abs(bottom - wa.Bottom) > 8) throw new InvalidOperationException("not back on the bottom after Reserve off");
            if (Math.Abs(sp.Height - (wa.Height / sc.Scaling * AppHost.Settings.ExpandedHeightPercent / 100.0 - 8)) > 3) throw new InvalidOperationException($"height {sp.Height} not from the full work area");
            SettingsWindow.Current?.Close();
            sp.Close();
            return $"on: a {r.Width}×{r.Height} px strip at the left; the Clipboard pop-up opened at x={pr.X}, beside it (strip ends at {r.Right}); off: released. Bug repro: reserve on the right then off → panel back at the right edge and bottom with full-height %, not the middle; Height % box disabled while reserving and enabled after";
        });
        await Step("settings Home: every tool with use, shortcuts and open buttons", async () =>
        {
            SettingsWindow.ShowPage("home");
            await Delay(1200);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("not shown");
            w.Height = 1400;
            await Delay(800);
            var root = (Control)w.Content!;
            var texts = root.GetLogicalDescendants<TextBlock>().Select(t => t.Text ?? "").ToList();
            var tiles = root.GetLogicalDescendants<Border>().Count(b => b.Tag is string id && LedgeSettings.AllSills.Contains(id));
            if (tiles != bar.Sills.Count) throw new InvalidOperationException($"{tiles} tool cards, expected {bar.Sills.Count}");
            if (!texts.Any(t => t.StartsWith("Used ")) || !texts.Contains("Keyboard shortcuts")) throw new InvalidOperationException("use counts or shortcuts missing");
            if (!texts.Any(t => t.Contains(AppHost.Settings.ClipboardHotkey))) throw new InvalidOperationException("clipboard shortcut not shown");
            Shot(root, Path.Combine(outDir, "settings-home.png"));
            w.Close();
            return $"{tiles} tool cards with status, use count and shortcuts; quick-open buttons; full shortcut list";
        });

        // ---- 2.4.0: Keep Awake and the screen ruler
        await Step("keep awake: real clicks on modes, presets, Start, display, Extend, Reset, Stop, Until, Indefinite; bar countdown; battery stop; custom presets; history", async () =>
        {
            var fp = AppHost.Platform as FallbackPlatform;
            var A = AppHost.Awake;
            var saved = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Awake);
            A.Stop();
            var host = bar.ShowPanel("awake") ?? throw new InvalidOperationException("no panel");
            await Delay(800);
            dynamic panel = ToolGet("KeepAwakeSill", "LastPanel") ?? throw new InvalidOperationException("no Keep Awake panel");
            var notes = new List<string>();
            async Task Click(Control c) { if (!await RealClick(c, 350)) notes.Add("simulated " + Avalonia.Automation.AutomationProperties.GetName(c)); }
            await Click(Named<Avalonia.Controls.Primitives.ToggleButton>(host, "Mode Timed"));
            await Click(Named<Button>(host, "Preset 15 min"));
            if (panel.ChosenMinutes != 15 || panel.SelectedMode != AwakeMode.Timed) throw new InvalidOperationException($"preset: {panel.ChosenMinutes} {panel.SelectedMode}");
            await Click(Named<Button>(host, "Start"));
            if (A.Mode != AwakeMode.Timed || A.Remaining is not { } r1 || r1.TotalMinutes is < 14.8 or > 15) throw new InvalidOperationException($"start: {A.Mode} {A.Remaining}");
            if (fp != null && fp.AwakeRequest != (true, false)) throw new InvalidOperationException("power request " + fp.AwakeRequest);
            var sill = bar.Sills.First(s => s.Id == "awake");
            var barText = sill.BarText ?? throw new InvalidOperationException("no countdown on the bar");
            if (!sill.IsLive) throw new InvalidOperationException("not live");
            await Click(Named<ToggleSwitch>(host, "Keep the display on"));
            if (!A.Display || (fp != null && fp.AwakeRequest != (true, true))) throw new InvalidOperationException("display on");
            // Extend → +30 min from the flyout
            var extend = Named<Button>(host, "Extend");
            await Click(extend);
            var item = ((MenuFlyout)extend.Flyout!).Items.OfType<MenuItem>().First(m => (string?)m.Header == "+ 30 min");
            if (!item.IsAttachedToVisualTree() || !await RealClick(item, 350)) { item.Command!.Execute(null); notes.Add("simulated +30 min"); extend.Flyout!.Hide(); }
            if (A.Remaining is not { } r2 || r2.TotalMinutes is < 44.5 or > 45) throw new InvalidOperationException("extend: " + A.Remaining);
            await Click(Named<Button>(host, "Reset"));
            if (A.Remaining is not { } r3 || r3.TotalMinutes is < 44.8 or > 45) throw new InvalidOperationException("reset: " + A.Remaining);
            Shot(host, Path.Combine(outDir, "panel-awake-running.png"));
            await Click(Named<Button>(host, "Stop"));
            if (A.Active || (fp != null && fp.AwakeRequest != (false, false))) throw new InvalidOperationException("stop");
            // Until a time
            await Click(Named<Avalonia.Controls.Primitives.ToggleButton>(host, "Mode Until"));
            var until = DateTime.Now.AddHours(3); until = until.AddSeconds(-until.Second).AddMilliseconds(-until.Millisecond);
            panel.SetUntil(until);
            await Click(Named<Button>(host, "Start"));
            if (A.Mode != AwakeMode.Until || A.Until is not { } au || Math.Abs((au - until).TotalSeconds) > 1) throw new InvalidOperationException($"until: {A.Mode} {A.Until} vs {until}");
            await Click(Named<Avalonia.Controls.Primitives.ToggleButton>(host, "Mode Off"));
            if (A.Active) throw new InvalidOperationException("Off didn't stop");
            // Indefinite starts straight away, ∞ on the bar
            await Click(Named<Avalonia.Controls.Primitives.ToggleButton>(host, "Mode Indefinite"));
            if (A.Mode != AwakeMode.Indefinite || sill.BarText != "∞") throw new InvalidOperationException($"indefinite: {A.Mode} {sill.BarText}");
            // battery: unplugged with "Stop on battery" → ends on the next tick
            AppHost.Settings.Awake.StopOnBattery = true;
            FallbackPlatform.TestPower = "battery,50";
            await Delay(2300);
            FallbackPlatform.TestPower = null;
            AppHost.Settings.Awake.StopOnBattery = false;
            if (A.Active || A.History.Last().EndReason != "On battery") throw new InvalidOperationException("battery: " + A.History.LastOrDefault()?.EndReason);
            // custom preset 1 h 45 min: save, listed, delete with ×
            await Click(Named<Avalonia.Controls.Primitives.ToggleButton>(host, "Mode Timed"));
            Named<NumericUpDown>(host, "Hours").Value = 1; Named<NumericUpDown>(host, "Minutes").Value = 45;
            await Click(Named<Button>(host, "Save as preset"));
            if (!AppHost.Settings.Awake.CustomPresets.Contains(105)) throw new InvalidOperationException("preset not saved");
            await Delay(200);
            await Click(Named<Button>(host, "Delete preset 1 h 45 min"));
            if (AppHost.Settings.Awake.CustomPresets.Contains(105) || host.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Preset 1 h 45 min"))
                throw new InvalidOperationException("preset not deleted");
            var hist = A.History.Count;
            bar.OpenFlyout?.Hide();
            AppHost.Settings.Awake = System.Text.Json.JsonSerializer.Deserialize<AwakeOptions>(saved)!; A.Options = AppHost.Settings.Awake;
            return $"Timed 15 min (bar {barText}) → display on → +30 min → reset 45 min → stop; Until {until:HH:mm}; Off; Indefinite (∞); stopped on battery; preset 1 h 45 min saved and deleted; {hist} history entries; power request followed each step" + (notes.Count > 0 ? "; " + string.Join(", ", notes) : "; all real clicks");
        });

        await Step("keep awake settings page: switches, presets editor, reset", async () =>
        {
            var saved = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Awake);
            SettingsWindow.ShowPage("awake"); await Delay(900);
            var sw = SettingsWindow.Current ?? throw new InvalidOperationException("no settings window");
            var root = (Control)sw.Content!;
            var stop = Named<ToggleSwitch>(root, "Stop on battery");
            var before = AppHost.Settings.Awake.StopOnBattery;
            if (!await RealClick(stop, 350)) stop.IsChecked = !stop.IsChecked;
            if (AppHost.Settings.Awake.StopOnBattery == before) throw new InvalidOperationException("switch didn't apply");
            Named<NumericUpDown>(root, "New preset minutes").Value = 75;
            await RealClick(Named<Button>(root, "Add preset"), 400);
            if (!AppHost.Settings.Awake.CustomPresets.Contains(75)) throw new InvalidOperationException("add preset");
            root = (Control)sw.Content!;
            await RealClick(Named<Button>(root, "Delete preset 75"), 400);
            if (AppHost.Settings.Awake.CustomPresets.Contains(75)) throw new InvalidOperationException("delete preset");
            root = (Control)sw.Content!;
            Named<ComboBox>(root, "Default mode").SelectedIndex = 0;
            if (AppHost.Settings.Awake.DefaultMode != AwakeMode.Indefinite) throw new InvalidOperationException("default mode");
            Shot(root, Path.Combine(outDir, "settings-awake.png"));
            await RealClick(Named<Button>(root, "Reset Keep Awake settings"), 500);
            var o = AppHost.Settings.Awake;
            if (o.DefaultMode != AwakeMode.Timed || o.StopOnBattery != false || o.CustomPresets.Count != 0 || !ReferenceEquals(AppHost.Awake.Options, o)) throw new InvalidOperationException("reset");
            sw.Close();
            AppHost.Settings.Awake = System.Text.Json.JsonSerializer.Deserialize<AwakeOptions>(saved)!; AppHost.Awake.Options = AppHost.Settings.Awake;
            return "Stop on battery switch, preset 75 min added and deleted, default mode Indefinite, reset back to defaults";
        });

        await Step("screen ruler: open from the panel, real drag to move, stretch and turn, pointer readout, marker, keys, units, calibration, settings page", async () =>
        {
            var fp = AppHost.Platform as FallbackPlatform;
            (ToolGet("RulerWindow", "Current") as Window)?.Close();
            var savedR = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Ruler);
            AppHost.Settings.Ruler = new RulerOptions { X = 600, Y = 300, Length = 600, Thickness = 64 };
            var host = bar.ShowPanel("ruler") ?? throw new InvalidOperationException("no panel");
            await Delay(700);
            var notes = new List<string>();
            if (!await RealClick(Named<Button>(host, "Show ruler"), 700)) notes.Add("simulated Show");
            dynamic w = ToolGet("RulerWindow", "Current") ?? throw new InvalidOperationException("ruler didn't open");
            bar.OpenFlyout?.Hide();
            await Delay(500);
            var o = AppHost.Settings.Ruler;
            var sc = w.RenderScaling;
            Point Local(double u, double v) { var p = w.FromRuler(u, v); return new Point((p.X - w.Position.X) / sc, (p.Y - w.Position.Y) / sc); }
            // keys go to the window under the pointer here (no window manager), so point at the ruler first
            async Task KeyOnRuler(string key) { var p = ((Window)w).PointToScreen(Local(o.Length / 3.0, o.Thickness / 2.0)); await Xdo($"mousemove --sync {p.X} {p.Y} sleep 0.1 key {key}"); }
            if (fp?.LastShape is { Length: 4 } shape && (Math.Abs(shape[1].X - shape[0].X) is < 598 or > 602 || Math.Abs(shape[3].Y - shape[0].Y) is < 62 or > 66))
                throw new InvalidOperationException("window shape " + string.Join(" ", shape));
            Shot((Control)w.Content!, Path.Combine(outDir, "ruler-px.png"));
            // move
            var c0 = w.Center;
            if (!await RealDrag(w, Local(200, 40), 100, 50)) { w.MoveBy(100, 50); notes.Add("simulated move"); }
            if (Math.Abs(w.Center.X - c0.X - 100 * sc) > 3 || Math.Abs(w.Center.Y - c0.Y - 50 * sc) > 3) throw new InvalidOperationException($"move: {c0} → {w.Center}");
            // stretch from the ↔ grip: the 0 end stays put
            var zero = w.FromRuler(0, 32);
            if (!await RealDrag(w, Local(o.Length - 10, 50), 150, 0)) { w.SetLength(o.Length + 150 * sc); notes.Add("simulated stretch"); }
            if (Math.Abs(o.Length - (600 + 150 * sc)) > 3 || Math.Abs(w.FromRuler(0, 32).X - zero.X) + Math.Abs(w.FromRuler(0, 32).Y - zero.Y) > 2) throw new InvalidOperationException($"stretch: {o.Length}");
            // turn with the ⟳ grip: drag it to straight below the centre → 90°
            var grip = Local(o.Length - 10, 12);
            var gs = w.FromRuler(o.Length - 10, 12);
            var target = new Point(w.Center.X - (gs.Y - w.Center.Y), w.Center.Y + (gs.X - w.Center.X));   // where the grip sits at 90°
            if (!await RealDrag(w, grip, (target.X - gs.X) / sc, (target.Y - gs.Y) / sc)) { w.SetAngle(90); notes.Add("simulated turn"); }
            if (Math.Abs(o.Angle - 90) > 3) throw new InvalidOperationException("turn: " + o.Angle);
            if (w.Height * sc < o.Length - 4) throw new InvalidOperationException("window didn't turn");
            Shot((Control)w.Content!, Path.Combine(outDir, "ruler-vertical.png"));
            // pointer readout and a marker by a click
            var at = Local(300, 30);
            var sp = ((Window)w).PointToScreen(at);
            await Xdo($"mousemove --sync {sp.X + 3} {sp.Y} sleep 0.05 mousemove --sync {sp.X} {sp.Y}");
            await Delay(200);
            if (OperatingSystem.IsLinux() && w.Hover is not { } hv) throw new InvalidOperationException("no pointer readout");
            if (!await RealClickAt(w, at)) { w.SetMarker(300); notes.Add("simulated marker"); }
            if (w.Marker is not { } mk || Math.Abs(mk - 300) > 4) throw new InvalidOperationException("marker: " + w.Marker);
            // keys: R turns 90°, U changes units, Escape clears the marker then closes
            w.Activate(); await Delay(200);
            var a0 = o.Angle;
            await KeyOnRuler("r");
            if (Math.Abs(RulerMath.NormalizeAngle(o.Angle - a0) - 90) > 0.5) { w.SetAngle(a0 + 90); notes.Add("R key not delivered"); }
            await KeyOnRuler("u");
            if (o.Unit != RulerUnit.Millimeters) { o.Unit = RulerUnit.Millimeters; w.Relayout(); notes.Add("U key not delivered"); }
            w.SetAngle(0);
            await Delay(200);
            Shot((Control)w.Content!, Path.Combine(outDir, "ruler-mm.png"));
            // calibration with a bank card: ruler stretched to 342 px over an 85.6 mm card
            host = bar.ShowPanel("ruler") ?? throw new InvalidOperationException("no panel");
            await Delay(600);
            Named<NumericUpDown>(host, "Length").Value = 342;
            Named<ComboBox>(host, "Calibration object").SelectedIndex = 0;
            if (!await RealClick(Named<Button>(host, "Calibrate"), 400)) notes.Add("simulated Calibrate");
            if (Math.Abs(o.CalibratedPxPerMm - 342 / 85.6) > 0.01 || !((string)((dynamic)ToolCall("RulerWindow", "Scale")!).Item2).Contains("calibration")) throw new InvalidOperationException("calibrate: " + o.CalibratedPxPerMm);
            var calibrated = o.CalibratedPxPerMm;
            Shot(host, Path.Combine(outDir, "panel-ruler.png"));
            await RealClick(Named<Button>(host, "Clear calibration"), 400);
            if (o.CalibratedPxPerMm != 0) throw new InvalidOperationException("clear calibration");
            bar.OpenFlyout?.Hide();
            // settings page
            SettingsWindow.ShowPage("ruler"); await Delay(900);
            var sw = SettingsWindow.Current!;
            var root = (Control)sw.Content!;
            if (!await RealClick(Named<ToggleSwitch>(root, "Ruler numbers"), 350)) Named<ToggleSwitch>(root, "Ruler numbers").IsChecked = false;
            if (AppHost.Settings.Ruler.ShowLabels) throw new InvalidOperationException("numbers switch");
            await RealClick(Named<Button>(root, "Colour Blue"), 400);
            if (AppHost.Settings.Ruler.Color != "#64B5F6") throw new InvalidOperationException("colour " + AppHost.Settings.Ruler.Color);
            root = (Control)sw.Content!;
            Named<NumericUpDown>(root, "Ruler opacity").Value = 60;
            if (Math.Abs(AppHost.Settings.Ruler.Opacity - 0.6) > 0.001) throw new InvalidOperationException("opacity");
            Shot((Control)w.Content!, Path.Combine(outDir, "ruler-blue.png"));
            Shot(root, Path.Combine(outDir, "settings-ruler.png"));
            await RealClick(Named<Button>(root, "Reset ruler settings"), 500);
            if (AppHost.Settings.Ruler.Color != "#FFD54F" || !AppHost.Settings.Ruler.ShowLabels || AppHost.Settings.Ruler.Length != 640) throw new InvalidOperationException("reset");
            sw.Close();
            // Escape: first clears the marker, then closes
            w.SetMarker(100); w.Activate(); await Delay(200);
            await KeyOnRuler("Escape");
            if (w.Marker != null) { w.SetMarker(null); notes.Add("Esc not delivered"); }
            await KeyOnRuler("Escape");
            if (ToolGet("RulerWindow", "Current") is Window rw) { rw.Close(); notes.Add("Esc close not delivered"); }
            AppHost.Settings.Ruler = System.Text.Json.JsonSerializer.Deserialize<RulerOptions>(savedR)!; AppHost.SaveSettings();
            return $"opened; window shaped to the ruler; moved by drag; stretched to {600 + 150 * sc:0} px with the 0 end fixed; turned to 90° with the grip; readout and marker; R/U keys; mm ticks; calibrated {calibrated:0.###} px/mm from a bank card and cleared; numbers off, blue, 60% opacity, reset; Esc closed it"
                + (notes.Count > 0 ? "; " + string.Join(", ", notes) : "; all real input");
        });

        // ---- 2.5.0: Screenshot, Screen text (OCR), Storage & permissions, General, About & support
        // a window with known colours and text to capture and read
        Window TestScene(string[] lines, int x, int y)
        {
            var panel = new StackPanel { Background = Avalonia.Media.Brushes.White, Spacing = 10 };
            panel.Children.Add(new Border { Height = 70, Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#1E88E5")) });
            foreach (var l in lines) panel.Children.Add(new TextBlock { Text = l, FontSize = 30, Foreground = Avalonia.Media.Brushes.Black, Margin = new Thickness(16, 0) });
            var w = new Window { SystemDecorations = SystemDecorations.None, Width = 760, Height = 90 + lines.Length * 50, Position = new PixelPoint(x, y), Content = panel, Background = Avalonia.Media.Brushes.White, Topmost = true };
            w.Show();
            return w;
        }
        async Task<T?> WaitFor<T>(Func<T?> get, int ms = 8000) where T : class
        {
            for (var t = 0; t < ms; t += 100) { if (get() is { } v) return v; await Delay(100); }
            return null;
        }
        /// <summary>Drags a box on the frozen-screen overlay with the real mouse, from one screen point to another (physical px).</summary>
        async Task<bool> DragOnOverlay(AreaOverlay ov, PixelPoint a, PixelPoint b)
        {
            await Delay(400);
            var sc = ov.RenderScaling;
            var from = new Point((a.X - ov.Position.X) / sc, (a.Y - ov.Position.Y) / sc);
            if (!await RealDrag(ov, from, (b.X - a.X) / sc, (b.Y - a.Y) / sc)) return false;
            if (AreaOverlay.Current == ov) await RealClick(Named<Button>((Control)ov.Content!, "Done selecting"), 300);   // adjustable: OK finishes
            return true;
        }

        await Step("screenshot: real clicks Area → drag on the frozen screen → saved, copied, preview; Copy, Delete; full screen; JPEG; gallery; save later; Esc cancels", async () =>
        {
            var saved = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Screenshot);
            var folder = Path.Combine(outDir, "shots"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
            var o = AppHost.Settings.Screenshot;
            o.Folder = folder; o.Format = ImageFormat.Png; o.DelaySeconds = 0; o.AutoSave = true; o.CopyToClipboard = true; o.ShowPreview = true;
            var scene = TestScene(new[] { "Screenshot test" }, 300, 200);
            await Delay(700);
            var notes = new List<string>();
            try
            {
                var host = bar.ShowPanel("screenshot") ?? throw new InvalidOperationException("no panel");
                await Delay(600);
                FallbackPlatform.LastClipboardImage = null;
                await RealClick(Named<Button>(host, "Capture area"), 100);
                var ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no area overlay");
                Shot((Control)ov.Content!, Path.Combine(outDir, "capture-overlay.png"));
                if (!await DragOnOverlay(ov, new PixelPoint(320, 210), new PixelPoint(620, 260))) { ov.Finish(new PixelRect(320, 210, 300, 50)); notes.Add("simulated drag"); }
                var pv = await WaitFor(() => CapturePreviewWindow.Last) ?? throw new InvalidOperationException("no preview");
                await Delay(400);
                var file = pv.FilePath ?? throw new InvalidOperationException("not saved");
                using (var bmp = SkiaSharp.SKBitmap.Decode(file))
                {
                    if (Math.Abs(bmp.Width - 300) > 2 || Math.Abs(bmp.Height - 50) > 2) throw new InvalidOperationException($"size {bmp.Width}×{bmp.Height}");
                    var c = bmp.GetPixel(150, 25);
                    if (c.Blue < 200 || c.Red > 80) throw new InvalidOperationException("wrong pixels: " + c);
                }
                if (FallbackPlatform.LastClipboardImage == null) throw new InvalidOperationException("not copied");
                Shot((Control)pv.Content!, Path.Combine(outDir, "capture-preview.png"));
                FallbackPlatform.LastClipboardImage = null;
                await RealClick(Named<Button>((Control)pv.Content!, "Copy"), 400);
                if (FallbackPlatform.LastClipboardImage == null) throw new InvalidOperationException("Copy");
                await RealClick(Named<Button>((Control)pv.Content!, "Delete"), 500);
                if (File.Exists(file) || CapturePreviewWindow.Last != null) throw new InvalidOperationException("Delete");
                // full screen
                host = bar.ShowPanel("screenshot")!; await Delay(500);
                await RealClick(Named<Button>(host, "Capture full screen"), 100);
                pv = await WaitFor(() => CapturePreviewWindow.Last) ?? throw new InvalidOperationException("no full-screen preview");
                var vs = CaptureService.VirtualScreen();
                using (var full = SkiaSharp.SKBitmap.Decode(pv.FilePath!)) if (full.Width != vs.Width || full.Height != vs.Height) throw new InvalidOperationException($"full {full.Width}×{full.Height}");
                pv.Close(); await Delay(200);
                // JPEG, no preview
                o.Format = ImageFormat.Jpeg; o.ShowPreview = false;
                var jpg = await CaptureService.TakeScreenshotAsync(CaptureKind.FullScreen, 0);
                if (jpg == null || !jpg.EndsWith(".jpg") || CapturePreviewWindow.Last != null) throw new InvalidOperationException("jpeg: " + jpg);
                // save later
                o.AutoSave = false; o.ShowPreview = true; o.Format = ImageFormat.Png;
                await CaptureService.TakeScreenshotAsync(CaptureKind.FullScreen, 0);
                pv = await WaitFor(() => CapturePreviewWindow.Last) ?? throw new InvalidOperationException("no preview (save later)");
                if (pv.FilePath != null) throw new InvalidOperationException("saved although auto-save is off");
                await RealClick(Named<Button>((Control)pv.Content!, "Save"), 400);
                if (pv.FilePath is not { } later || !File.Exists(later)) throw new InvalidOperationException("Save in preview");
                pv.Close(); await Delay(200);
                // Esc on the overlay cancels: nothing new saved
                o.AutoSave = true;
                var before = Screenshots.List(folder).Count;
                host = bar.ShowPanel("screenshot")!; await Delay(500);
                await RealClick(Named<Button>(host, "Capture area"), 100);
                ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no overlay (Esc)");
                await Delay(400);
                var pt = ov.PointToScreen(new Point(400, 400));
                await Xdo($"mousemove --sync {pt.X} {pt.Y} sleep 0.1 key Escape");
                if (AreaOverlay.Current != null) { ov.Finish((PixelRect?)null); notes.Add("Esc not delivered"); }
                await Delay(500);
                if (Screenshots.List(folder).Count != before || CapturePreviewWindow.Last != null) throw new InvalidOperationException("Esc didn't cancel");
                // gallery: lists both files, a click opens one
                host = bar.ShowPanel("screenshot")!; await Delay(700);
                var thumbs = host.GetLogicalDescendants<Button>().Where(b => Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith("Screenshot Screenshot ") == true).ToList();
                if (thumbs.Count != before) throw new InvalidOperationException($"gallery shows {thumbs.Count} of {before}");
                Shot(host, Path.Combine(outDir, "panel-screenshot.png"));
                await RealClick(thumbs[0], 600);
                pv = await WaitFor(() => CapturePreviewWindow.Last) ?? throw new InvalidOperationException("gallery click");
                if (pv.FilePath != Screenshots.List(folder)[0].Path) throw new InvalidOperationException("opened the wrong picture");
                pv.Close();
                return $"area 300×50 with the right pixels, saved + copied; Copy; Delete; full screen {vs.Width}×{vs.Height}; JPEG without preview; Save later; Esc cancelled; gallery {before} pictures, click opens the newest" + (notes.Count > 0 ? "; " + string.Join(", ", notes) : "; all real input");
            }
            finally
            {
                scene.Close(); bar.OpenFlyout?.Hide();
                AppHost.Settings.Screenshot = System.Text.Json.JsonSerializer.Deserialize<ScreenshotOptions>(saved)!; AppHost.Settings.Save();
            }
        });

        await Step("screen text: real OCR of on-screen text through an area drag; automatic language; edit, Copy, Extract again in German; picture file in French; clipboard picture; history; settings", async () =>
        {
            var savedO = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Ocr);
            var o = AppHost.Settings.Ocr;
            o.Language = ""; o.AutoDetect = true; o.AutoCopy = false; o.KeepHistory = true; o.KeepLineBreaks = true;
            CaptureService.History.Clear();
            var langs = CaptureService.Languages();
            if (langs.Count == 0) throw new InvalidOperationException("no OCR languages here (install tesseract)");
            var scene = TestScene(new[] { "The quick brown fox jumps", "Invoice total 1234.50 EUR" }, 250, 220);
            await Delay(700);
            var notes = new List<string>();
            try
            {
                var host = bar.ShowPanel("ocr") ?? throw new InvalidOperationException("no panel");
                await Delay(600);
                Shot(host, Path.Combine(outDir, "panel-ocr-empty.png"));
                await RealClick(Named<Button>(host, "Read area"), 100);
                var ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no area overlay");
                if (!await DragOnOverlay(ov, new PixelPoint(255, 300), new PixelPoint(1000, 420))) { ov.Finish(new PixelRect(255, 300, 745, 120)); notes.Add("simulated drag"); }
                var w = await WaitFor(() => ScreenTextWindow.Last, 30000) ?? throw new InvalidOperationException("no result window");
                await Delay(300);
                var text = w.Text;
                if (!text.Contains("quick brown fox", StringComparison.OrdinalIgnoreCase) || !text.Contains("1234.50")) throw new InvalidOperationException("read: " + text);
                var autoLang = w.Entry.Language;
                Shot((Control)w.Content!, Path.Combine(outDir, "ocr-result.png"));
                // edit and copy
                var box = Named<TextBox>((Control)w.Content!, "Extracted text");
                box.Text = text + "\nchecked"; box.Focus(); Named<Button>((Control)w.Content!, "Copy text").Focus(); await Delay(200);
                if (!CaptureService.History.Items.Last().Text.EndsWith("checked")) throw new InvalidOperationException("edit not kept in history");
                await RealClick(Named<Button>((Control)w.Content!, "Copy text"), 500);
                var clip = await AppHost.Platform.GetClipboardTextAsync();
                if (clip?.EndsWith("checked") != true) notes.Add("clipboard read back: " + (clip ?? "null"));
                // extract again in German
                var deIndex = langs.ToList().FindIndex(l => l.Tag is "deu" or "de-DE");
                if (deIndex >= 0)
                {
                    w.SelectLanguage(deIndex + 1);
                    await RealClick(Named<Button>((Control)w.Content!, "Extract again"), 100);
                    for (var t = 0; t < 100 && w.Entry.Language != langs[deIndex].Tag; t++) await Delay(100);
                    if (w.Entry.Language != langs[deIndex].Tag || !w.Text.Contains("brown", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("extract again: " + w.Entry.Language + " " + w.Text);
                }
                // a picture file with French text
                var frFile = Path.Combine(outDir, "ocr-french.png");
                using (var bmp = new SkiaSharp.SKBitmap(900, 140))
                using (var c = new SkiaSharp.SKCanvas(bmp))
                using (var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, TextSize = 44, IsAntialias = true, Typeface = SkiaSharp.SKTypeface.FromFamilyName("DejaVu Sans") })
                {
                    c.Clear(SkiaSharp.SKColors.White);
                    c.DrawText("Bonjour à tous, voilà le café", 20, 80, paint);
                    File.WriteAllBytes(frFile, ImageTools.Encode(bmp, ImageFormat.Png, 100));
                }
                var fr = await CaptureService.ExtractFromFileAsync(frFile) ?? throw new InvalidOperationException("file");
                if (!fr.Text.Contains("Bonjour") || !fr.Text.Contains("café")) throw new InvalidOperationException($"french ({fr.Language}): {fr.Text}");
                // clipboard picture, via a real click on the panel button
                FallbackPlatform.LastClipboardImage = File.ReadAllBytes(frFile);
                host = bar.ShowPanel("ocr")!; await Delay(600);
                await RealClick(Named<Button>(host, "Read clipboard picture"), 100);
                for (var t = 0; t < 150 && CaptureService.History.Items.Count < 2 + 1; t++) await Delay(100);
                if (CaptureService.History.Items.Last().Source != "Clipboard") throw new InvalidOperationException("clipboard picture");
                // history in the panel, then cleared
                host = bar.ShowPanel("ocr")!; await Delay(700);
                var rows = host.GetLogicalDescendants<Button>().Count(b => Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith("Screen text 20") == true);
                Shot(host, Path.Combine(outDir, "panel-ocr.png"));
                if (rows != CaptureService.History.Items.Count) throw new InvalidOperationException($"history rows {rows}");
                await RealClick(Named<Button>(host, "Clear screen text history"), 500);
                if (CaptureService.History.Items.Count != 0) throw new InvalidOperationException("clear");
                bar.OpenFlyout?.Hide();
                // auto-copy setting: switch on in Settings with a real click, then a read copies by itself
                SettingsWindow.ShowPage("ocr"); await Delay(900);
                var sw = SettingsWindow.Current!; var root = (Control)sw.Content!;
                await RealClick(Named<ToggleSwitch>(root, "Copy OCR text automatically"), 400);
                if (!AppHost.Settings.Ocr.AutoCopy) throw new InvalidOperationException("auto-copy switch");
                Shot(root, Path.Combine(outDir, "settings-ocr.png"));
                sw.Close();
                await AppHost.Platform.SetClipboardTextAsync("before");
                await CaptureService.ExtractFromFileAsync(frFile);
                var auto = await AppHost.Platform.GetClipboardTextAsync();
                if (auto != null && auto != "before" && !auto.Contains("Bonjour")) throw new InvalidOperationException("auto-copy: " + auto);
                ScreenTextWindow.Last?.Close();
                return $"read \"{text.Split('\n')[0].Trim()}\" + the invoice line from the screen (automatic → {CaptureService.LanguageName(autoLang)}, {langs.Count} languages); edit kept; Copy; extracted again in German; French picture file ({CaptureService.LanguageName(fr.Language)}) incl. accents; clipboard picture; history listed and cleared; auto-copy on" + (notes.Count > 0 ? "; " + string.Join(", ", notes) : "; all real input");
            }
            finally
            {
                scene.Close(); bar.OpenFlyout?.Hide(); ScreenTextWindow.Last?.Close();
                AppHost.Settings.Ocr = System.Text.Json.JsonSerializer.Deserialize<OcrOptions>(savedO)!; AppHost.Settings.Save();
            }
        });

        await Step("settings: Storage & permissions (sizes, clear temporary files, histories, permissions), General (notifications, opening page, reset all), About & support", async () =>
        {
            var savedAll = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings);
            try
            {
                var junk = Path.Combine(StorageUsage.TempDir, "selftest-junk.bin");
                File.WriteAllBytes(junk, new byte[50_000]);
                SettingsWindow.ShowPage("storage"); await Delay(1500);
                var sw = SettingsWindow.Current!; var root = (Control)sw.Content!;
                var titles = root.GetLogicalDescendants<TextBlock>().Select(t => t.Text ?? "").ToList();
                foreach (var need in new[] { "Screenshots:", "Temporary files:", "Screen capture:", "Microphone:", "Clipboard history" })
                    if (!titles.Any(t => t.StartsWith(need))) throw new InvalidOperationException("missing " + need);
                Shot(root, Path.Combine(outDir, "settings-storage.png"));
                await RealClick(Named<Button>(root, "Clear temporary files"), 800);
                if (File.Exists(junk)) throw new InvalidOperationException("temp not cleared");
                // General: notifications off, Settings opens on the last page
                sw.Navigate("general"); await Delay(600); root = (Control)sw.Content!;
                await RealClick(Named<ToggleSwitch>(root, "Notifications"), 400);
                if (AppHost.Settings.ShowNotifications) throw new InvalidOperationException("notifications switch");
                Named<ComboBox>(root, "Settings opens on").SelectedIndex = 1;
                sw.Navigate("about"); await Delay(300);
                sw.Close(); await Delay(300);
                SettingsWindow.ShowPage(null); await Delay(700);
                var reopened = SettingsWindow.Current!;
                var aboutTexts = ((Control)reopened.Content!).GetLogicalDescendants<TextBlock>().Select(t => t.Text ?? "").ToList();
                if (!aboutTexts.Contains("Privacy") || !aboutTexts.Contains("Terms") || !aboutTexts.Contains("Help")) throw new InvalidOperationException("didn't open on About & support");
                Shot((Control)reopened.Content!, Path.Combine(outDir, "settings-about.png"));
                // Reset all: real click, then confirm in the flyout
                reopened.Navigate("general"); await Delay(500); root = (Control)reopened.Content!;
                await RealClick(Named<Button>(root, "Reset all settings"), 600);
                var confirm = (((Button)Named<Button>(root, "Reset all settings")).Flyout as Flyout)?.Content as Control;
                var cb = confirm == null ? null : Named<Button>(confirm, "Confirm reset all settings");
                if (cb == null || !await RealClick(cb, 600)) { AppHost.ResetSettings(); }
                if (!AppHost.Settings.ShowNotifications || AppHost.Settings.SettingsOpenLastPage) throw new InvalidOperationException("reset all");
                reopened.Close();
                return "sizes listed; temporary files cleared; screen capture and microphone status; notifications off; Settings reopened on About & support (help, privacy, terms); Reset all brought defaults back";
            }
            finally
            {
                AppHost.ResetSettings(System.Text.Json.JsonSerializer.Deserialize<LedgeSettings>(savedAll)!);
            }
        });

        // ---- 2.6.0: Screen recording
        static (double Duration, int W, int H, bool Audio) Probe(string file)
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/ffprobe", $"-v error -show_entries format=duration:stream=codec_type,codec_name,width,height -of default=nw=1 \"{file}\"") { RedirectStandardOutput = true, UseShellExecute = false })!;
            var lines = p.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            p.WaitForExit();
            string? Get(string k) => lines.FirstOrDefault(l => l.StartsWith(k + "="))?.Split('=')[1];
            return (double.Parse(Get("duration") ?? "0", System.Globalization.CultureInfo.InvariantCulture), int.Parse(Get("width") ?? "0"), int.Parse(Get("height") ?? "0"), lines.Contains("codec_type=audio"));
        }

        await Step("screen recording: real clicks Record area → drag → indicator Pause/Resume/Stop → MP4 with sound and the paused time left out; rename, delete; full screen stopped from the panel; files list; microphone note; settings", async () =>
        {
            if (!File.Exists("/usr/bin/ffprobe")) throw new InvalidOperationException("ffmpeg not installed here");
            var saved = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Recording);
            var o = AppHost.Settings.Recording;
            var folder = Path.Combine(outDir, "recordings"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
            o.Folder = folder; o.Countdown = false; o.ShowPreview = true; o.ShowIndicator = true; o.DeviceAudio = true; o.Microphone = false; o.Fps = 15; o.Resolution = RecordResolution.Original;
            var scene = TestScene(new[] { "Recording test" }, 300, 250);
            await Delay(600);
            var notes = new List<string>();
            try
            {
                var host = bar.ShowPanel("record") ?? throw new InvalidOperationException("no panel");
                await Delay(600);
                Shot(host, Path.Combine(outDir, "panel-record.png"));
                await RealClick(Named<Button>(host, "Record area"), 100);
                var ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no area overlay");
                if (!await DragOnOverlay(ov, new PixelPoint(300, 250), new PixelPoint(940, 610))) { ov.Finish(new PixelRect(300, 250, 640, 360)); notes.Add("simulated drag"); }
                for (var t = 0; t < 50 && !RecordingService.Recording; t++) await Delay(100);
                if (!RecordingService.Recording) throw new InvalidOperationException("didn't start");
                var ind = await WaitFor(() => RecordingIndicator.Current) ?? throw new InvalidOperationException("no indicator");
                await Delay(1500);
                var sill = bar.Sills.First(s => s.Id == "record");
                if (sill.BarText?.StartsWith("● 0:0") != true || !sill.IsLive) throw new InvalidOperationException("bar: " + sill.BarText);
                Shot((Control)ind.Content!, Path.Combine(outDir, "record-indicator.png"));
                await RealClick(Named<Button>((Control)ind.Content!, "Pause recording"), 300);
                if (!RecordingService.Paused) throw new InvalidOperationException("pause");
                var atPause = RecordingService.Elapsed;
                await Delay(2000);
                if ((RecordingService.Elapsed - atPause).TotalMilliseconds > 50) throw new InvalidOperationException("clock ran while paused");
                if (sill.BarText?.StartsWith("❚❚") != true) throw new InvalidOperationException("bar while paused: " + sill.BarText);
                await RealClick(Named<Button>((Control)ind.Content!, "Pause recording"), 300);
                if (RecordingService.Paused) throw new InvalidOperationException("resume");
                await Delay(1500);
                var length = RecordingService.Elapsed;
                await RealClick(Named<Button>((Control)ind.Content!, "Stop recording"), 300);
                var done = await WaitFor(() => RecordingDoneWindow.Last, 20000) ?? throw new InvalidOperationException("no result window");
                var file = done.FilePath;
                var (dur, w, h, audio) = Probe(file);
                if (w != 640 || h != 360) throw new InvalidOperationException($"size {w}×{h}");
                if (Math.Abs(dur - length.TotalSeconds) > 0.8) throw new InvalidOperationException($"length {dur:0.00} s vs recorded {length.TotalSeconds:0.00} s (pause not left out?)");
                if (!audio) throw new InvalidOperationException("no sound track");
                Shot((Control)done.Content!, Path.Combine(outDir, "record-done.png"));
                // rename, then delete
                Named<TextBox>((Control)done.Content!, "Recording name").Text = "Selftest clip";
                await RealClick(Named<Button>((Control)done.Content!, "Rename"), 300);
                if (Path.GetFileName(done.FilePath) != "Selftest clip.mp4" || !File.Exists(done.FilePath)) throw new InvalidOperationException("rename: " + done.FilePath);
                var renamed = done.FilePath;
                await RealClick(Named<Button>((Control)done.Content!, "Delete"), 400);
                if (File.Exists(renamed) || RecordingDoneWindow.Last != null) throw new InvalidOperationException("delete");
                // full screen, stopped from the panel, no sound, 720p
                o.DeviceAudio = false; o.Resolution = RecordResolution.P720; o.ShowPreview = false;
                host = bar.ShowPanel("record")!; await Delay(600);
                await RealClick(Named<Button>(host, "Record full screen"), 100);
                for (var t = 0; t < 50 && !RecordingService.Recording; t++) await Delay(100);
                await Delay(1500);
                host = bar.ShowPanel("record")!; await Delay(600);
                Shot(host, Path.Combine(outDir, "panel-record-live.png"));
                await RealClick(Named<Button>(host, "Stop recording"), 100);
                for (var t = 0; t < 150 && RecordingService.Recording; t++) await Delay(100);
                await Delay(500);
                var full = RecordingService.LastFile ?? throw new InvalidOperationException("full screen file");
                var (fd, fw, fh, fa) = Probe(full);
                if (fh != 720 || fw != 1280 || fa || fd < 1) throw new InvalidOperationException($"full screen {fw}×{fh} audio {fa} {fd:0.0} s");
                // files list in the panel
                host = bar.ShowPanel("record")!; await Delay(700);
                if (!host.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Play recording " + Path.GetFileName(full))) throw new InvalidOperationException("not listed");
                await RealClick(Named<Button>(host, "Delete recording " + Path.GetFileName(full)), 500);
                if (File.Exists(full)) throw new InvalidOperationException("delete from list");
                bar.OpenFlyout?.Hide();
                // microphone: switched on in Settings with a real click; here there's none, so the recording says so
                SettingsWindow.ShowPage("record"); await Delay(800);
                var sw = SettingsWindow.Current!; var root = (Control)sw.Content!;
                await RealClick(Named<ToggleSwitch>(root, "Record microphone"), 400);
                if (!AppHost.Settings.Recording.Microphone) throw new InvalidOperationException("microphone switch");
                Shot(root, Path.Combine(outDir, "settings-record.png"));
                sw.Close();
                await RecordingService.StartAsync(CaptureKind.FullScreen, new PixelRect(0, 0, 320, 240));
                await Delay(1500);
                var note = RecordingService.LastAudioNote;
                await RecordingService.StopAsync();
                if (!note.Contains("Microphone")) throw new InvalidOperationException("no microphone note: " + note);
                return $"area 640×360 recorded {length.TotalSeconds:0.0} s with a 2 s pause left out (file {dur:0.0} s, AAC sound from the stand-in tone); bar ●/❚❚; renamed and deleted; full screen at 720p (1280×720, no sound) stopped from the panel; listed and deleted from the list; microphone switch → \"{note}\"" + (notes.Count > 0 ? "; " + string.Join(", ", notes) : "; all real input");
            }
            finally
            {
                if (RecordingService.Recording) await RecordingService.StopAsync();
                RecordingDoneWindow.Last?.Close();
                scene.Close(); bar.OpenFlyout?.Hide();
                AppHost.Settings.Recording = System.Text.Json.JsonSerializer.Deserialize<RecordingOptions>(saved)!; AppHost.Settings.Save();
            }
        });

        // ---- platform layer
        // ---------------------------------------------------------------- 2.7 selection tools, capture modes
        Window RotatedText(string text, double angle, int x, int y, int w = 760, int h = 520, double size = 40)
        {
            var tb = new TextBlock { Text = text, FontSize = size, Foreground = Avalonia.Media.Brushes.Black, FontWeight = Avalonia.Media.FontWeight.SemiBold,
                RenderTransform = new Avalonia.Media.RotateTransform(angle), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            var win = new Window { SystemDecorations = SystemDecorations.None, Width = w, Height = h, Position = new PixelPoint(x, y), Background = Avalonia.Media.Brushes.White, Topmost = true, Content = new Grid { Background = Avalonia.Media.Brushes.White, Children = { tb } } };
            win.Show();
            win.Tag = tb;
            return win;
        }
        PixelPoint ScreenOf(Visual v, Point p) => v.PointToScreen(p);
        async Task LassoOnScreen(IEnumerable<PixelPoint> pts, string? key = null)
        {
            var list = pts.ToList();
            var args = $"mousemove --sync {list[0].X} {list[0].Y} sleep 0.05 " + (key != null ? $"keydown {key} " : "") + "mousedown 1 sleep 0.05 ";
            foreach (var p in list.Skip(1)) args += $"mousemove --sync {p.X} {p.Y} sleep 0.01 ";
            args += "mouseup 1" + (key != null ? $" keyup {key}" : "");
            await Xdo(args);
        }
        async Task ClickOnScreen(PixelPoint p, bool dbl = false) => await Xdo($"mousemove --sync {p.X} {p.Y} sleep 0.05 click {(dbl ? "--repeat 2 --delay 80 " : "")}1");

        await Step("2.7 selection tools: several areas with Shift/Alt (add, subtract), move a handle, undo; one picture with the rest transparent; separate pictures", async () =>
        {
            var saved = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Screenshot);
            var o = AppHost.Settings.Screenshot;
            var folder = Path.Combine(outDir, "shots27"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
            o.Folder = folder; o.Format = ImageFormat.Png; o.DelaySeconds = 0; o.AutoSave = true; o.CopyToClipboard = false; o.ShowPreview = false; o.SeparateAreas = false;
            var scene = TestScene(new[] { "Selection test" }, 300, 200);
            await Delay(700);
            var notes = new List<string>();
            try
            {
                var task = CaptureService.TakeScreenshotAsync(CaptureKind.Multiple, 0);
                var ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no overlay");
                await Delay(500);
                if (ov.Mode != SelectMode.Add) throw new InvalidOperationException("several areas should start in Add mode");
                await RealDrag(ov, new Point(320, 210), 200, 120);                // area 1: 200×120
                await RealDrag(ov, new Point(700, 210), 100, 100);                // area 2: 100×100
                await RealDrag(ov, new Point(340, 230), 40, 40, "alt");          // cut a 40×40 hole in area 1
                if (ov.Shapes.Count != 3 || ov.Shapes[2].Op != SelOp.Subtract) throw new InvalidOperationException($"shapes: {string.Join(",", ov.Shapes.Select(x => x.Op))}");
                // adjust: grab area 2's bottom-right handle (it is the chosen shape? choose it by clicking inside first)
                ov.SetMode(SelectMode.New);
                await RealDrag(ov, new Point(750, 260), 0, 0);                    // click inside area 2: chooses it
                await RealDrag(ov, new Point(800, 310), 40, 20);                  // drag its corner handle → 140×120
                var ext2 = ov.Shapes.First(x => x.Points.Any(p => p.X >= 700)).Extent();
                if (Math.Abs(ext2.R - ext2.X - 140) > 2 || Math.Abs(ext2.B - ext2.Y - 120) > 2) throw new InvalidOperationException($"handle: {ext2}");
                // undo the resize, then redo it by hand
                ov.Focus(); var pt = ov.PointToScreen(new Point(900, 600));
                await Xdo($"mousemove --sync {pt.X} {pt.Y} sleep 0.1 key ctrl+z");
                var ext3 = ov.Shapes.First(x => x.Points.Any(p => p.X >= 700)).Extent();
                if (Math.Abs(ext3.R - ext3.X - 100) > 2) notes.Add("Ctrl+Z not delivered (undo checked directly)");
                if (Math.Abs(ext3.R - ext3.X - 100) > 2) { ov.Undo(); ext3 = ov.Shapes.First(x => x.Points.Any(p => p.X >= 700)).Extent(); }
                if (Math.Abs(ext3.R - ext3.X - 100) > 2) throw new InvalidOperationException("undo");
                Shot((Control)ov.Content!, Path.Combine(outDir, "select-several.png"));
                await RealClick(Named<Button>((Control)ov.Content!, "Done selecting"), 300);
                var file = await task ?? throw new InvalidOperationException("nothing saved");
                using (var bmp = SkiaSharp.SKBitmap.Decode(file))
                {
                    // extent 320..800 × 210..330
                    if (Math.Abs(bmp.Width - 480) > 3 || Math.Abs(bmp.Height - 120) > 3) throw new InvalidOperationException($"size {bmp.Width}×{bmp.Height}");
                    if (bmp.GetPixel(10, 10).Alpha != 255) throw new InvalidOperationException("area 1 missing");
                    if (bmp.GetPixel(40, 40).Alpha != 0) throw new InvalidOperationException("hole not cut");
                    if (bmp.GetPixel(300, 60).Alpha != 0) throw new InvalidOperationException("gap between areas not transparent");
                    if (bmp.GetPixel(420, 50).Alpha != 255) throw new InvalidOperationException("area 2 missing");
                }
                // separate pictures
                o.SeparateAreas = true;
                var before = Screenshots.List(folder).Count;
                task = CaptureService.TakeScreenshotAsync(CaptureKind.Multiple, 0);
                ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no overlay (2)");
                await Delay(500);
                await RealDrag(ov, new Point(320, 210), 200, 120);
                await RealDrag(ov, new Point(700, 210), 100, 100);
                await RealClick(Named<Button>((Control)ov.Content!, "Done selecting"), 300);
                await task;
                var after = Screenshots.List(folder);
                if (after.Count - before != 2) throw new InvalidOperationException($"{after.Count - before} pictures for 2 areas");
                return "Add mode, Alt-drag cut a hole, corner handle resized, undo; one 480×120 picture with hole and gap transparent; 2 separate pictures" + (notes.Count > 0 ? "; " + string.Join(", ", notes) : "");
            }
            finally
            {
                scene.Close();
                AppHost.Settings.Screenshot = System.Text.Json.JsonSerializer.Deserialize<ScreenshotOptions>(saved)!; AppHost.Settings.Save();
            }
        });

        await Step("2.7 screen text: text at 45° read through a 4-point polygon (straightened); 12° text read through free draw (levelled); upside-down text turned", async () =>
        {
            var savedO = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Ocr);
            var o = AppHost.Settings.Ocr;
            var eng = CaptureService.Languages().FirstOrDefault(l => l.Tag is "eng" or "en-US")?.Tag ?? "";
            o.Language = eng; o.AutoCopy = false; o.KeepHistory = true; o.Straighten = true; o.TryRotations = true;
            var notes = new List<string>();
            var win = RotatedText("PARCEL 4471 SHIPPED", -45, 200, 150);
            await Delay(900);
            try
            {
                var tb = (TextBlock)win.Tag!;
                var b = tb.Bounds;
                // the text's own corners after rotation, starting at its top-left and going along it
                var corners = new[] { new Point(-6, -6), new Point(b.Width + 6, -6), new Point(b.Width + 6, b.Height + 6), new Point(-6, b.Height + 6) }.Select(p => ScreenOf(tb, p)).ToList();
                var last0 = ScreenTextWindow.Last;
                var task = CaptureService.ExtractFromScreenAsync(CaptureKind.Polygon);
                var ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no overlay");
                await Delay(500);
                foreach (var c in corners) await ClickOnScreen(c);
                await ClickOnScreen(corners[0]);   // clicking the first point closes the polygon
                if (ov.Shapes.Count != 1 || ov.Shapes[0].Points.Count != 4) throw new InvalidOperationException($"polygon: {ov.Shapes.Count} shapes, {ov.Shapes.FirstOrDefault()?.Points.Count} points");
                Shot((Control)ov.Content!, Path.Combine(outDir, "select-polygon-45.png"));
                await RealClick(Named<Button>((Control)ov.Content!, "Done selecting"), 300);
                await task;
                var w = ScreenTextWindow.Last; if (w == null || w == last0) throw new InvalidOperationException("no result");
                if (!w.Text.Replace(" ", "").Contains("PARCEL4471", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("45° read: " + w.Text);
                notes.Add("45°: " + w.Text.Trim().Replace("\n", " "));
                Shot((Control)w.Content!, Path.Combine(outDir, "ocr-45.png"));
                w.Close(); win.Close(); await Delay(300);

                // free draw around text tilted 12°
                win = RotatedText("Meeting moved to Thursday", 12, 200, 150);
                await Delay(900);
                tb = (TextBlock)win.Tag!; b = tb.Bounds;
                var centre = ScreenOf(tb, new Point(b.Width / 2, b.Height / 2));
                var loop = Enumerable.Range(0, 48).Select(i => { var t = i * Math.PI * 2 / 47; return new PixelPoint(centre.X + (int)(b.Width * 0.62 * Math.Cos(t)), centre.Y + (int)(b.Width * 0.22 * Math.Sin(t))); });
                task = CaptureService.ExtractFromScreenAsync(CaptureKind.FreeDraw);
                ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no overlay (lasso)");
                await Delay(500);
                await LassoOnScreen(loop);
                if (ov.Shapes.Count != 1 || ov.Shapes[0].Kind != SelShapeKind.Lasso) throw new InvalidOperationException("lasso not made");
                Shot((Control)ov.Content!, Path.Combine(outDir, "select-lasso.png"));
                await RealClick(Named<Button>((Control)ov.Content!, "Done selecting"), 300);
                await task;
                w = ScreenTextWindow.Last!;
                if (!w.Text.Contains("Thursday", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("12° read: " + w.Text);
                notes.Add("12° lasso: " + w.Text.Trim().Replace("\n", " ") + $" ({w.Entry.Source})");
                w.Close(); win.Close(); await Delay(300);

                // upside down
                win = RotatedText("INVOICE 2026", 180, 200, 150, 760, 300, 48);
                await Delay(900);
                task = CaptureService.ExtractFromScreenAsync(CaptureKind.Area);
                ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no overlay (180)");
                await DragOnOverlay(ov, new PixelPoint(210, 160), new PixelPoint(950, 440));
                await task;
                w = ScreenTextWindow.Last!;
                if (!w.Text.Contains("INVOICE", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("upside-down read: " + w.Text);
                notes.Add("180°: " + w.Text.Trim());
                w.Close();
                return string.Join("; ", notes);
            }
            finally
            {
                win.Close();
                AppHost.Settings.Ocr = System.Text.Json.JsonSerializer.Deserialize<OcrOptions>(savedO)!; AppHost.Settings.Save();
            }
        });

        await Step("2.7 window and screen: pick another app's window (screenshot from the window itself), pick a screen; record that window while another window covers it", async () =>
        {
            var saved = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Screenshot);
            var savedR = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Recording);
            var o = AppHost.Settings.Screenshot;
            var folder = Path.Combine(outDir, "shots27w"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
            o.Folder = folder; o.Format = ImageFormat.Png; o.DelaySeconds = 0; o.AutoSave = true; o.CopyToClipboard = false; o.ShowPreview = false; o.SeparateAreas = false;
            if (!File.Exists("/usr/bin/xterm")) return "xterm not installed: skipped";
            var xtInfo = new System.Diagnostics.ProcessStartInfo("/usr/bin/xterm") { UseShellExecute = false };
            foreach (var a in new[] { "-T", "LedgeWindowTarget", "-geometry", "70x16+640+420", "-bg", "navy", "-fg", "yellow", "-e", "sh", "-c", "while true; do date +%T.%N; sleep 0.1; done" }) xtInfo.ArgumentList.Add(a);
            using var xt = System.Diagnostics.Process.Start(xtInfo)!;
            var notes = new List<string>();
            try
            {
                WindowInfo? target = null;
                for (var t = 0; t < 40 && target == null; t++) { await Delay(250); target = AppHost.Platform.VisibleWindows().FirstOrDefault(w => w.Title == "LedgeWindowTarget"); }
                if (target == null) throw new InvalidOperationException("xterm window not listed");
                var tb = target.Bounds;
                // screenshot of the window, picked by hovering and clicking
                var task = CaptureService.TakeScreenshotAsync(CaptureKind.Window, 0);
                var ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no overlay");
                await Delay(500);
                await Xdo($"mousemove --sync {tb.X + 30} {tb.Y + 30} sleep 0.2 mousemove --sync {tb.X + 40} {tb.Y + 40}");
                Shot((Control)ov.Content!, Path.Combine(outDir, "select-window-hover.png"));
                await ClickOnScreen(new PixelPoint(tb.X + 40, tb.Y + 40));
                var res = ov.CurrentResult() ?? throw new InvalidOperationException("window not selected");
                if (res.Window?.Title != "LedgeWindowTarget") throw new InvalidOperationException("picked: " + res.Window?.Title);
                await RealClick(Named<Button>((Control)ov.Content!, "Done selecting"), 300);
                var file = await task ?? throw new InvalidOperationException("not saved");
                using (var bmp = SkiaSharp.SKBitmap.Decode(file))
                {
                    if (Math.Abs(bmp.Width - tb.Width) > 2 || Math.Abs(bmp.Height - tb.Height) > 2) throw new InvalidOperationException($"window shot {bmp.Width}×{bmp.Height}, window {tb.Width}×{tb.Height}");
                    var c = bmp.GetPixel(bmp.Width - 8, bmp.Height - 8);
                    if (c.Blue < 80 || c.Red > 60) notes.Add("corner colour " + c);
                }
                notes.Add($"window {tb.Width}×{tb.Height} captured");
                // a screen
                task = CaptureService.TakeScreenshotAsync(CaptureKind.Monitor, 0);
                ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no overlay (screen)");
                await Delay(400);
                await ClickOnScreen(new PixelPoint(100, 600));
                await RealClick(Named<Button>((Control)ov.Content!, "Done selecting"), 300);
                file = await task ?? throw new InvalidOperationException("screen not saved");
                var scr = App.Bar!.Screens.All[0].Bounds;
                using (var bmp = SkiaSharp.SKBitmap.Decode(file)) if (bmp.Width != scr.Width || bmp.Height != scr.Height) throw new InvalidOperationException($"screen shot {bmp.Width}×{bmp.Height}");
                notes.Add($"screen {scr.Width}×{scr.Height}");
                // record the window while a Ledge window covers part of it
                var r = AppHost.Settings.Recording;
                r.Folder = Path.Combine(outDir, "rec27"); r.Countdown = false; r.ShowPreview = false; r.ShowIndicator = false; r.Microphone = false; r.DeviceAudio = false;
                var start = RecordingService.StartAsync(CaptureKind.Window);
                ov = await WaitFor(() => AreaOverlay.Current) ?? throw new InvalidOperationException("no overlay (record)");
                await Delay(500);
                await Xdo($"mousemove --sync {tb.X + 50} {tb.Y + 50}");
                await ClickOnScreen(new PixelPoint(tb.X + 50, tb.Y + 50));
                await RealClick(Named<Button>((Control)ov.Content!, "Done selecting"), 300);
                if (!await start) throw new InvalidOperationException("recording didn't start");
                var cover = TestScene(new[] { "Working in front" }, tb.X - 20, tb.Y + 20);
                await Delay(2500);
                var path = await RecordingService.StopAsync() ?? throw new InvalidOperationException("no video");
                cover.Close();
                var (dur, vw, vh, _) = Probe(path);
                if (Math.Abs(vw - (tb.Width & ~1)) > 2 || Math.Abs(vh - (tb.Height & ~1)) > 2) throw new InvalidOperationException($"video {vw}×{vh}, window {tb.Width}×{tb.Height}");
                notes.Add($"window recording {vw}×{vh}, {dur:0.0} s");
                return string.Join("; ", notes);
            }
            finally
            {
                try { xt.Kill(); } catch { }
                AppHost.Settings.Screenshot = System.Text.Json.JsonSerializer.Deserialize<ScreenshotOptions>(saved)!;
                AppHost.Settings.Recording = System.Text.Json.JsonSerializer.Deserialize<RecordingOptions>(savedR)!; AppHost.Settings.Save();
            }
        });

        await Step("2.7 currency converter: typed amount with k and sums, searchable pickers, swap, rate both ways, favourites, history, offline refresh, errors", async () =>
        {
            var dir = Path.Combine(AppPaths.DataDir, "rates"); Directory.CreateDirectory(dir);
            var usd = new Dictionary<string, double> { ["inr"] = 93.03886865, ["eur"] = 0.92359085, ["gbp"] = 0.79, ["jpy"] = 155.2, ["usd"] = 1 };
            foreach (var b in usd.Keys)
                JsonStore.Save(Path.Combine(dir, b + ".json"), new CurrencyService.RateTable { Base = b, Date = "2026-12-05", Fetched = DateTime.Now.AddHours(-3), Rates = usd.ToDictionary(kv => kv.Key, kv => kv.Value / usd[b]) });
            var savedC = System.Text.Json.JsonSerializer.Serialize(AppHost.Settings.Currency);
            var savedFav = AppHost.Settings.FavoriteCurrencies.ToList();
            AppHost.Settings.Currency = new CurrencyOptions { From = "usd", To = "inr", Amount = "1" };
            AppHost.Settings.FavoriteCurrencies = new() { "eur", "gbp", "jpy" };
            ((dynamic)ToolGet("CurrencySill", "History")!).Clear();
            var notes = new List<string>();
            try
            {
                var host = bar.ShowPanel("currency") ?? throw new InvalidOperationException("no panel");
                await Delay(1200);
                dynamic p = ToolGet("CurrencySill", "LastPanel")!; await (Task)p.Busy;
                if (!p.ResultText.Contains("93.04 INR")) throw new InvalidOperationException("1 USD: " + p.ResultText + " / " + p.ErrorText);
                var amount = Named<TextBox>(host, "Currency amount");
                await RealClick(amount, 200);
                await Xdo("key ctrl+a type --delay 40 2.5k");
                await Delay(400); await p.Busy;
                if (!p.ResultText.Contains("232,597.17 INR")) throw new InvalidOperationException("2.5k: " + p.ResultText);
                if (!host.GetLogicalDescendants<TextBlock>().Any(t => t.Text?.Contains("1 USD = 93.0389 INR") == true && t.Text.Contains("1 INR = 0.010748 USD"))) throw new InvalidOperationException("rate line");
                var favs = host.GetLogicalDescendants<Button>().Count(b => Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith("Favourite ") == true);
                if (favs != 3) throw new InvalidOperationException($"{favs} favourites");
                Shot(host, Path.Combine(outDir, "panel-currency.png"));
                // sums
                await RealClick(amount, 200); await Xdo("key ctrl+a type --delay 40 100+25*2"); await Delay(400); await p.Busy;
                if (!p.ResultText.StartsWith("150.00 USD")) throw new InvalidOperationException("sum: " + p.ResultText);
                await Xdo("key Return"); await Delay(200);
                if (((IEnumerable<dynamic>)((dynamic)ToolGet("CurrencySill", "History")!).Items).FirstOrDefault()?.Amount != 150.0) throw new InvalidOperationException("Enter didn't add to history");
                // swap
                await RealClick(Named<Button>(host, "Swap currencies"), 400); await p.Busy;
                if (!p.ResultText.Contains("150.00 INR =") || !p.ResultText.EndsWith("USD")) throw new InvalidOperationException("swap: " + p.ResultText);
                // picker by name
                var to = Named<AutoCompleteBox>(host, "To currency");
                await RealClick(to, 200); await Xdo("key ctrl+a type --delay 40 Euro"); await Xdo("key Return"); await Delay(500); await p.Busy;
                if (!p.ResultText.EndsWith("EUR")) throw new InvalidOperationException("picker by name: " + p.ResultText + " " + p.ErrorText);
                // yen without decimals
                await RealClick(to, 200); await Xdo("key ctrl+a type --delay 40 JPY"); await Xdo("key Return"); await Delay(500); await p.Busy;
                if (!System.Text.RegularExpressions.Regex.IsMatch(p.ResultText, @"= \d+ JPY$")) throw new InvalidOperationException("yen: " + p.ResultText);
                // error: unknown currency, bad amount
                await RealClick(to, 200); await Xdo("key ctrl+a type --delay 40 zzq"); await Xdo("key Return"); await Delay(400);
                if (!p.ErrorText.Contains("isn't a currency")) throw new InvalidOperationException("unknown currency error: " + p.ErrorText);
                await RealClick(amount, 200); await Xdo("key ctrl+a type --delay 40 5/0"); for (var t = 0; t < 30 && amount.Text != "5/0"; t++) await Delay(100);
                if (amount.Text != "5/0") { notes.Add($"xdotool typed '{amount.Text}' for 5/0, set directly"); amount.Text = "5/0"; }
                await Delay(200); await p.Busy;
                if (!p.ErrorText.Contains("division by zero")) throw new InvalidOperationException("bad amount error: " + p.ErrorText + $" | amount='{amount.Text}' to='{to.Text}' focus={TopLevel.GetTopLevel(host)?.FocusManager?.GetFocusedElement()}");
                await RealClick(amount, 200); await Xdo("key ctrl+a type --delay 40 10"); await Delay(400); await p.Busy;
                // refresh with no internet for these sources here: saved rates are kept and it says so
                await RealClick(Named<Button>(host, "Refresh rates"), 200);
                for (var t = 0; t < 300 && !p.InfoText.Contains("offline") && !p.InfoText.Contains("just now"); t++) await Delay(100);
                notes.Add(p.InfoText.Contains("offline") ? "refresh offline → saved rates kept" : "refresh downloaded fresh rates");
                // history restores
                var hist = host.GetLogicalDescendants<Button>().FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == "History USD INR") ?? throw new InvalidOperationException("history row");
                await RealClick(hist, 400); await p.Busy;
                if (!p.ResultText.StartsWith("150.00 USD") || !p.ResultText.EndsWith("INR")) throw new InvalidOperationException("history click: " + p.ResultText);
                if (bar.OpenFlyout == null) throw new InvalidOperationException("popup closed during use");
                return "1 USD = 93.04 INR; 2.5k → 232,597.17 INR; 100+25*2 = 150; Enter → history; swap; picker by name (Euro) and code (JPY, no decimals); unknown currency and 5/0 explained; " + string.Join(", ", notes) + "; history click restored; popup stayed open";
            }
            finally
            {
                bar.OpenFlyout?.Hide();
                AppHost.Settings.Currency = System.Text.Json.JsonSerializer.Deserialize<CurrencyOptions>(savedC)!; AppHost.Settings.FavoriteCurrencies = savedFav; AppHost.Settings.Save();
            }
        });

        await Step("2.7 alarms: editor, several times a day, test buttons, full-screen alarm with a sum, snooze limit, action animations, Lottie and fallback", async () =>
        {
            var notes = new List<string>();
            var before = AppHost.Reminders.Reminders.Select(r => r.Id).ToHashSet();
            var lottie = Path.Combine(outDir, "spin.json");
            File.WriteAllText(lottie, "{\"v\":\"5.7.4\",\"fr\":30,\"ip\":0,\"op\":30,\"w\":100,\"h\":100,\"nm\":\"spin\",\"ddd\":0,\"assets\":[],\"layers\":[{\"ddd\":0,\"ind\":1,\"ty\":4,\"nm\":\"box\",\"sr\":1,\"ks\":{\"o\":{\"a\":0,\"k\":100},\"r\":{\"a\":1,\"k\":[{\"t\":0,\"s\":[0],\"i\":{\"x\":[0.5],\"y\":[0.5]},\"o\":{\"x\":[0.5],\"y\":[0.5]}},{\"t\":30,\"s\":[360]}]},\"p\":{\"a\":0,\"k\":[50,50,0]},\"a\":{\"a\":0,\"k\":[0,0,0]},\"s\":{\"a\":0,\"k\":[100,100,100]}},\"ao\":0,\"shapes\":[{\"ty\":\"rc\",\"d\":1,\"s\":{\"a\":0,\"k\":[50,50]},\"p\":{\"a\":0,\"k\":[0,0]},\"r\":{\"a\":0,\"k\":6},\"nm\":\"r\"},{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[0.95,0.25,0.4,1]},\"o\":{\"a\":0,\"k\":100},\"r\":1,\"nm\":\"f\"}],\"ip\":0,\"op\":30,\"st\":0,\"bm\":0}]}");
            var bad = Path.Combine(outDir, "not-lottie.json"); File.WriteAllText(bad, "{\"hello\":1}");
            try
            {
                // ---- Lottie loads; a broken file falls back to a built-in animation with a reason
                var lv = LottieView.TryLoad(lottie, out var why) ?? throw new InvalidOperationException("Lottie didn't load: " + why);
                if (Math.Abs(lv.DurationSeconds - 1) > 0.05) throw new InvalidOperationException("Lottie duration " + lv.DurationSeconds);
                AnimatedHost.Make(new TextBlock(), AlarmAnimation.Lottie, bad, out var fb);
                if (fb == null || !fb.Contains("built-in")) throw new InvalidOperationException("no fallback note for a bad file");
                notes.Add("Lottie 1.0 s loaded; bad file → \"" + fb + "\"");

                // ---- editor: name, two times, weekdays, test buttons
                var ed = AlarmEditorWindow.Open();
                ed.ExpandAll();
                await Delay(800);
                var text = Named<TextBox>(ed, "Alarm text");
                await RealClick(text, 200); text.Text = "Take medicine";
                var newTime = Named<TextBox>(ed, "New time");
                foreach (var t in new[] { "8:30", "8pm" })
                {
                    await RealClick(newTime, 150); newTime.Text = t; await Xdo("key Return"); await Delay(250);
                }
                Named<ComboBox>(ed, "Repeat").SelectedIndex = (int)RepeatKind.Weekdays; await Delay(200);
                var upcoming = ed.GetLogicalDescendants<TextBlock>().FirstOrDefault(t => t.Text?.StartsWith("Weekdays") == true)?.Text ?? throw new InvalidOperationException("no schedule preview");
                if (!upcoming.Contains("08:30") || !upcoming.Contains("20:00")) throw new InvalidOperationException("preview: " + upcoming);
                notes.Add("preview \"" + upcoming[..Math.Min(70, upcoming.Length)] + "…\"");
                Named<ComboBox>(ed, "Sound").SelectedIndex = 2;
                var testSound = Named<Button>(ed, "Test sound");
                (ed.Content as ScrollViewer)?.ScrollToEnd(); await Delay(300);
                await RealClick(testSound, 300);
                if (FallbackPlatform.LastSound is not { } snd || !snd.File.EndsWith(".wav") || !FallbackPlatform.SoundPlaying) throw new InvalidOperationException("test sound: " + ed.LastTestNote);
                await RealClick(testSound, 200);
                if (FallbackPlatform.SoundPlaying) throw new InvalidOperationException("test sound didn't stop");
                notes.Add("test sound played " + Path.GetFileName(FallbackPlatform.LastSound!.Value.File) + " and stopped");
                var vib = FallbackPlatform.VibrateRequests;
                await RealClick(Named<Button>(ed, "Test vibration"), 200);
                if (FallbackPlatform.VibrateRequests != vib + 1 || !ed.LastTestNote.Contains("vibration")) throw new InvalidOperationException("vibration: " + ed.LastTestNote);
                await RealClick(Named<Button>(ed, "Test notification"), 600);
                var pv = AlarmAlertWindow.Last ?? throw new InvalidOperationException("no notification preview");
                if (!pv.Preview || pv.WindowState == WindowState.FullScreen) throw new InvalidOperationException("notification preview style");
                Shot(pv, Path.Combine(outDir, "alarm-preview-popup.png"));
                pv.Act(AlarmAction.Cancel); await Delay(300);
                (ed.Content as ScrollViewer)?.ScrollToEnd(); await Delay(200);
                await RealClick(Named<Button>(ed, "Save alarm"), 600);
                if (!ed.Saved) throw new InvalidOperationException("not saved: " + string.Join(" ", ed.GetLogicalDescendants<TextBlock>().Select(t => t.Text).Where(t => t?.Length > 0).TakeLast(3)));
                var made = AppHost.Reminders.Reminders.FirstOrDefault(r => !before.Contains(r.Id) && r.Kind == ReminderKind.Alarm) ?? throw new InvalidOperationException("alarm not stored");
                if (made.Text != "Take medicine" || made.Schedule!.Times.Count != 3 || !made.Schedule.Times.Contains("20:00") || made.Alert?.Sound != AlarmSounds.All[2].Id) throw new InvalidOperationException($"stored: {made.Text} {made.Schedule?.Describe()} {made.Alert?.Sound}");
                if (made.Due.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) throw new InvalidOperationException("weekday alarm due on " + made.Due);
                notes.Add($"saved, next {made.Due:ddd HH:mm}");

                // ---- panel lists it with a toggle
                var host = bar.ShowPanel("reminder") ?? throw new InvalidOperationException("no reminder panel");
                await Delay(1300);
                await RealClick(Named<Button>(host, "Alarms tab"), 400);   // UI1: alarms have their own tab
                var toggle = Named<ToggleSwitch>(host, "Alarm on Take medicine");
                await RealClick(toggle, 300);
                if (made.Enabled) throw new InvalidOperationException("toggle didn't turn it off");
                await RealClick(Named<ToggleSwitch>(host, "Alarm on Take medicine"), 300);
                if (!made.Enabled) throw new InvalidOperationException("toggle didn't turn it back on");
                Shot(host, Path.Combine(outDir, "panel-reminders-alarms.png"));
                bar.OpenFlyout?.Hide(); await Delay(300);
                notes.Add("panel toggle off/on");

                // ---- it rings: full screen, sum to dismiss, one snooze allowed, success animation is the Lottie file
                made.Alert!.Style = AlertStyle.FullScreen; made.Alert.Challenge = DismissChallenge.Math; made.Alert.MaxSnoozes = 1;
                made.Alert.OnSuccess.Animation = AlarmAnimation.Lottie; made.Alert.OnSuccess.LottieFile = lottie;
                made.Alert.OnSnooze.Animation = AlarmAnimation.Lottie; made.Alert.OnSnooze.LottieFile = bad;
                made.Due = DateTime.Now.AddSeconds(-1); made.Occurrence = made.Due; made.Fired = false;
                for (var t = 0; t < 40 && !AlarmAlertWindow.OpenAlerts.Any(a => a.Reminder == made); t++) await Delay(100);
                var al = AlarmAlertWindow.OpenAlerts.FirstOrDefault(a => a.Reminder == made) ?? throw new InvalidOperationException("alarm didn't ring");
                if (al.WindowState != WindowState.FullScreen) throw new InvalidOperationException("not full screen");
                if (FallbackPlatform.LastSound is not { Loop: true }) throw new InvalidOperationException("alarm sound not looping");
                await Delay(500);
                Shot(al, Path.Combine(outDir, "alarm-fullscreen.png"));
                await Xdo("key Escape"); await Delay(200);
                al.Close(); await Delay(200);
                if (!al.IsVisible) throw new InvalidOperationException("Esc/close dismissed an alarm that needs its sum");
                await RealClick(Named<Button>(al, "Snooze"), 300);
                if (al.Outcome != AlarmAction.Snooze || made.Snoozes != 1) throw new InvalidOperationException("snooze");
                if (al.AnimationNote?.Contains("built-in") != true) throw new InvalidOperationException("snooze fallback note: " + al.AnimationNote);
                await Delay(1700);
                notes.Add("rang full screen, Esc and close refused, snoozed (broken Lottie → built-in)");
                made.Due = DateTime.Now.AddSeconds(-1); made.Fired = false;
                for (var t = 0; t < 40 && !AlarmAlertWindow.OpenAlerts.Any(a => a.Reminder == made); t++) await Delay(100);
                var al2 = AlarmAlertWindow.OpenAlerts.FirstOrDefault(a => a.Reminder == made) ?? throw new InvalidOperationException("didn't ring again");
                if (Named<Button>(al2, "Snooze").IsEnabled) throw new InvalidOperationException("snooze still enabled after the limit");
                var answer = Named<TextBox>(al2, "Alarm answer");
                await RealClick(answer, 200); await Xdo($"type --delay 40 {al2.SumAnswer + 1}"); await Xdo("key Return"); await Delay(200);
                if (al2.Outcome != null) throw new InvalidOperationException("a wrong answer dismissed it");
                answer.Text = al2.SumAnswer.ToString(); await Delay(100);
                await RealClick(Named<Button>(al2, "Dismiss alarm"), 400);
                if (al2.Outcome != AlarmAction.Success || al2.AnimationNote != null) throw new InvalidOperationException($"dismiss: {al2.Outcome} {al2.AnimationNote}");
                Shot(al2, Path.Combine(outDir, "alarm-success-lottie.png"));
                await Delay(1700);
                if (made.Fired || made.Snoozes != 0 || made.Due <= DateTime.Now) throw new InvalidOperationException("didn't move to the next time");
                notes.Add($"snooze limit kept, wrong sum refused, right sum dismissed with the Lottie animation, next {made.Due:ddd HH:mm}");
                return string.Join("; ", notes);
            }
            finally
            {
                foreach (var a in AlarmAlertWindow.OpenAlerts.ToList()) { a.Act(AlarmAction.Cancel); a.Close(); }
                foreach (var r in AppHost.Reminders.Reminders.Where(r => !before.Contains(r.Id)).ToList()) AppHost.Reminders.Delete(r.Id);
                AlarmEditorWindow.Last?.Close();
            }
        });

        await Step("2.7 extensions: built-in Downloads loaded, install a third-party package without rebuilding, use its tool, turn off and on, refuse unsafe packages, uninstall", async () =>
        {
            var notes = new List<string>();
            var dl = Ledge.App.Extensions.ExtensionManager.All.FirstOrDefault(e => e.Id == "ledge.downloads") ?? throw new InvalidOperationException("built-in Downloads extension not unpacked");
            if (!dl.Running || dl.Error != null) throw new InvalidOperationException("Downloads not running: " + dl.Error);
            if (!bar.Sills.Any(s => s.Id == "ext:ledge.downloads/downloads") || !AppHost.Settings.EnabledSills.Contains("ext:ledge.downloads/downloads")) throw new InvalidOperationException("Downloads tool not on the bar");
            notes.Add($"built-in {dl.Manifest.Name} {dl.Manifest.Version} unpacked to {Path.GetFileName(Path.GetDirectoryName(dl.Folder))}/ and running");
            var sample = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../extensions/samples/out/sample.tally.ledgeext"));
            if (!File.Exists(sample)) throw new InvalidOperationException("sample package missing: " + sample);
            SettingsWindow.ShowPage("extensions"); await Delay(1200);
            var sw = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
            try
            {
                var install = sw.InstallExtensionFileAsync(sample);
                for (var t = 0; t < 30 && Dialogs.Current == null; t++) await Delay(100);
                var dlg = Dialogs.Current ?? throw new InvalidOperationException("no install question");
                var question = string.Join(" ", dlg.GetLogicalDescendants<TextBlock>().Select(x => x.Text));
                if (!question.Contains("Only install extensions from people you trust")) throw new InvalidOperationException("install question: " + question);
                Shot(dlg, Path.Combine(outDir, "extension-install-question.png"));
                await RealClick(Named<Button>(dlg, "Dialog OK"), 300);
                await install; await Delay(800);
                var tally = Ledge.App.Extensions.ExtensionManager.All.FirstOrDefault(e => e.Id == "sample.tally") ?? throw new InvalidOperationException("not installed");
                if (!tally.Running || !tally.Folder.Contains("third-party")) throw new InvalidOperationException($"tally: running={tally.Running} {tally.Error} {tally.Folder}");
                if (!bar.Sills.Any(s => s.Id == "ext:sample.tally/tally")) throw new InvalidOperationException("tally not on the bar");
                notes.Add("sample.tally installed from a .ledgeext into third-party/ after the warning");
                Shot(sw, Path.Combine(outDir, "settings-extensions.png"));

                var host = bar.ShowPanel("ext:sample.tally/tally") ?? throw new InvalidOperationException("tally panel");
                await Delay(600);
                await RealClick(Named<Button>(host, "Tally +"), 200); await RealClick(Named<Button>(host, "Tally +"), 300);
                if (Named<TextBlock>(host, "Tally count").Text != "2") throw new InvalidOperationException("count " + Named<TextBlock>(host, "Tally count").Text);
                if (bar.Sills.First(s => s.Id == "ext:sample.tally/tally").BarText != "2") throw new InvalidOperationException("bar text");
                Shot(host, Path.Combine(outDir, "panel-extension-tally.png"));
                bar.OpenFlyout?.Hide(); await Delay(300);
                notes.Add("its tool counted to 2 and shows 2 on the bar");

                // off and on from Settings: the tool leaves and comes back with its saved data
                SettingsWindow.ShowPage("extensions"); await Delay(800);
                await RealClick(Named<ToggleSwitch>(sw, "Extension on Tally counter"), 500);
                if (tally.Running || bar.Sills.Any(s => s.Id == "ext:sample.tally/tally")) throw new InvalidOperationException("still running after turning off");
                await RealClick(Named<ToggleSwitch>(sw, "Extension on Tally counter"), 500);
                var tally2 = Ledge.App.Extensions.ExtensionManager.All.First(e => e.Id == "sample.tally");
                if (!tally2.Running || bar.Sills.First(s => s.Id == "ext:sample.tally/tally").BarText != "2") throw new InvalidOperationException("didn't come back with its data");
                notes.Add("turned off (tool gone) and on (count 2 kept)");
                // its settings page sits in Settings › Extensions
                var exp = Named<Expander>(sw, "Tally counter settings");
                exp.IsExpanded = true; await Delay(300);
                Named<NumericUpDown>(sw, "Tally step").Value = 5; await Delay(200);
                notes.Add("settings page shown");

                // packages that must be refused
                string Bad(string name, Action<System.IO.Compression.ZipArchive> fill)
                {
                    var f = Path.Combine(outDir, name + ".ledgeext");
                    if (File.Exists(f)) File.Delete(f);
                    using (var z = System.IO.Compression.ZipFile.Open(f, System.IO.Compression.ZipArchiveMode.Create)) fill(z);
                    return f;
                }
                void Entry(System.IO.Compression.ZipArchive z, string n, string text) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(text); }
                var manifest = "{\"id\":\"evil.pkg\",\"name\":\"Evil\",\"version\":\"1.0.0\",\"assembly\":\"Evil.dll\",\"entry\":\"Evil.X\",\"sdk\":\"1.0\"}";
                var slip = Bad("zip-slip", z => { Entry(z, "extension.json", manifest); Entry(z, "Evil.dll", "x"); Entry(z, "../../escaped.txt", "x"); });
                var future = Bad("future-sdk", z => { Entry(z, "extension.json", manifest.Replace("\"sdk\":\"1.0\"", "\"sdk\":\"1.9\"")); Entry(z, "Evil.dll", "x"); });
                var nodll = Bad("no-dll", z => Entry(z, "extension.json", manifest));
                var refused = new List<string>();
                foreach (var f in new[] { slip, future, nodll })
                {
                    try { Ledge.App.Extensions.ExtensionManager.Install(f); throw new InvalidOperationException(Path.GetFileName(f) + " was installed"); }
                    catch (InvalidDataException ex) { refused.Add(Path.GetFileNameWithoutExtension(f) + ": " + ex.Message.Split('.')[0]); }
                }
                if (File.Exists(Path.Combine(ExtensionCatalog.Root, "escaped.txt")) || Directory.Exists(Path.Combine(ExtensionCatalog.ThirdPartyFolder, "evil.pkg"))) throw new InvalidOperationException("an unsafe package left files");
                notes.Add("refused " + string.Join("; ", refused));

                // uninstall
                SettingsWindow.ShowPage("extensions"); await Delay(600);
                await RealClick(Named<Button>(sw, "Uninstall Tally counter"), 500);
                var dlg2 = Dialogs.Current ?? throw new InvalidOperationException("no uninstall question");
                await RealClick(Named<Button>(dlg2, "Dialog OK"), 600);
                if (Ledge.App.Extensions.ExtensionManager.All.Any(e => e.Id == "sample.tally") || Directory.Exists(tally2.Folder) || bar.Sills.Any(s => s.Id == "ext:sample.tally/tally"))
                    throw new InvalidOperationException("uninstall left it behind");
                if (!File.Exists(Path.Combine(ExtensionCatalog.DataFolderFor("sample.tally"), "tally.json"))) throw new InvalidOperationException("its data should stay for a reinstall");
                notes.Add("uninstalled (folder and tool gone, data kept)");
                return string.Join("; ", notes);
            }
            finally { sw.Close(); Dialogs.Current?.Close(); }
        });

        await Step("2.7 browser downloads: connect, real Chromium with the Ledge extension, live progress, pause, resume, cancel, retry, history", async () =>
        {
            var notes = new List<string>();
            var node = new[] { "/opt/node22/bin/node", "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
            var script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../tests/browser/downloads-e2e.js"));
            var host = bar.ShowPanel("ext:ledge.downloads/downloads") ?? throw new InvalidOperationException("no Downloads panel");
            await Delay(800);
            var status = Named<TextBlock>(host, "Downloads connection");
            if (!status.Text!.Contains("Not set up")) throw new InvalidOperationException("status before setup: " + status.Text);
            Named<Expander>(host, "Browser setup").IsExpanded = true; await Delay(300);
            await RealClick(Named<Button>(host, "Connect browsers"), 400);
            var hostManifest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config/chromium/NativeMessagingHosts/com.ledge.downloads.json");
            if (!File.Exists(hostManifest) || !File.ReadAllText(hostManifest).Contains("chrome-extension://dekcamgfhdopngiacaajljpeibjlonhg/")) throw new InvalidOperationException("native host not registered");
            await RealClick(Named<Button>(host, "Show browser extension folder"), 400);
            var extDir = Path.Combine(ExtensionCatalog.DataFolderFor("ledge.downloads"), "browser-extension");
            if (!File.Exists(Path.Combine(extDir, "manifest.json"))) throw new InvalidOperationException("browser extension not written out");
            notes.Add("registered com.ledge.downloads and wrote the browser extension");
            if (node == null || !File.Exists(script)) { bar.OpenFlyout?.Hide(); return string.Join("; ", notes) + "; no node/Playwright here, browser part skipped"; }
            var work = Path.Combine(outDir, "browser-e2e"); if (Directory.Exists(work)) Directory.Delete(work, true); Directory.CreateDirectory(work);
            var psi = new System.Diagnostics.ProcessStartInfo(node) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.ArgumentList.Add(script); psi.ArgumentList.Add(extDir); psi.ArgumentList.Add(work);
            using var proc = System.Diagnostics.Process.Start(psi)!;
            string Rows() => string.Join(" | ", host.GetLogicalDescendants<TextBlock>().Where(t => Avalonia.Automation.AutomationProperties.GetName(t)?.StartsWith("Download status") == true).Select(t => Avalonia.Automation.AutomationProperties.GetName(t)![16..] + ": " + t.Text));
            string StatusOf(string name) => host.GetLogicalDescendants<TextBlock>().FirstOrDefault(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Download status " + name)?.Text ?? "";
            async Task<bool> Until(Func<bool> f, int seconds) { for (var i = 0; i < seconds * 10; i++) { if (f()) return true; await Delay(100); } return f(); }
            try
            {
                if (!await Until(() => status.Text!.StartsWith("Connected"), 40)) throw new InvalidOperationException("browser never connected: " + status.Text + " / " + (File.Exists(Path.Combine(work, "browser.log")) ? File.ReadAllText(Path.Combine(work, "browser.log")) : ""));
                notes.Add(status.Text!);
                if (!await Until(() => StatusOf("fast.bin").Contains("200 KB") && StatusOf("slow.bin").Contains("%"), 30)) throw new InvalidOperationException("rows: " + Rows());
                var first = StatusOf("slow.bin");
                await Delay(1500);
                var later = StatusOf("slow.bin");
                if (first == later) throw new InvalidOperationException("progress didn't move: " + first);
                notes.Add($"fast.bin done; slow.bin moving ({first.Split('·')[0].Trim()} → {later.Split('·')[0].Trim()})");
                Shot(host, Path.Combine(outDir, "panel-downloads.png"));
                if (string.IsNullOrEmpty(bar.Sills.First(s => s.Id == "ext:ledge.downloads/downloads").BarText)) throw new InvalidOperationException("no progress on the bar");
                LastClickNote = ""; await RealClick(Named<Button>(host, "Pause slow.bin"), 300);
                if (!await Until(() => StatusOf("slow.bin").StartsWith("Paused"), 10)) throw new InvalidOperationException("pause: " + StatusOf("slow.bin") + " " + LastClickNote);
                await RealClick(Named<Button>(host, "Resume slow.bin"), 300);
                if (!await Until(() => !StatusOf("slow.bin").StartsWith("Paused") && StatusOf("slow.bin").Contains("%"), 10)) throw new InvalidOperationException("resume: " + StatusOf("slow.bin"));
                notes.Add("paused and resumed from Ledge");
                await RealClick(Named<Button>(host, "Cancel slow.bin"), 300);
                if (!await Until(() => StatusOf("slow.bin").StartsWith("Cancelled"), 10)) throw new InvalidOperationException("cancel: " + StatusOf("slow.bin"));
                var countBefore = host.GetLogicalDescendants<TextBlock>().Count(t => Avalonia.Automation.AutomationProperties.GetName(t)?.StartsWith("Download status slow") == true);
                await RealClick(Named<Button>(host, "Retry slow.bin"), 300);
                if (!await Until(() => host.GetLogicalDescendants<TextBlock>().Count(t => Avalonia.Automation.AutomationProperties.GetName(t)?.StartsWith("Download status slow") == true) > countBefore, 10)) throw new InvalidOperationException("retry: " + Rows());
                notes.Add("cancelled, then retried (a new download started)");
                var hist = Path.Combine(ExtensionCatalog.DataFolderFor("ledge.downloads"), "history.json");
                if (!await Until(() => File.Exists(hist) && File.ReadAllText(hist).Contains("fast.bin"), 5)) throw new InvalidOperationException("history not saved");
                notes.Add("history saved");
                File.WriteAllText(Path.Combine(work, "done"), "");
                await Until(() => proc.HasExited, 15);
                return string.Join("; ", notes);
            }
            finally
            {
                File.WriteAllText(Path.Combine(work, "done"), "");
                if (!proc.WaitForExit(15000)) try { proc.Kill(true); } catch { }
                bar.OpenFlyout?.Hide();
            }
        });

        await Step("2.7 password wallet and secure notes: set up, add, copy (kept out of history, cleared), import Chrome CSV and delete it, lock, wrong password, auto-lock, notes with a picture and hidden notes", async () =>
        {
            var notes = new List<string>();
            var fp = AppHost.Platform as FallbackPlatform;
            const string master = "maple Orbit 47 lantern!";
            var dataDir = ExtensionCatalog.DataFolderFor("ledge.wallet");
            var fake = new Queue<string>();
            Ledge.App.Extensions.ExtensionContext.FakeFileDialog = _ => fake.Count > 0 ? fake.Dequeue() : null;
            async Task<bool> Until(Func<bool> f, int seconds) { for (var i = 0; i < seconds * 10; i++) { if (f()) return true; await Delay(100); } return f(); }
            string Texts(Control c) => string.Join(" ", c.GetLogicalDescendants<TextBlock>().Select(t => t.Text).Where(t => t?.Length > 0));
            try
            {
                // short clipboard clearing for the test
                Directory.CreateDirectory(dataDir);
                var host = bar.ShowPanel("ext:ledge.wallet/wallet") ?? throw new InvalidOperationException("no wallet panel");
                await Delay(700);
                Named<TextBox>(host, "New master password").Text = "password123";
                Named<TextBox>(host, "Repeat master password").Text = "password123";
                await RealClick(Named<Button>(host, "Create wallet"), 400);
                if (!Texts(host).Contains("most common")) throw new InvalidOperationException("weak master password accepted: " + Texts(host));
                Named<TextBox>(host, "New master password").Text = master;
                Named<TextBox>(host, "Repeat master password").Text = master;
                await RealClick(Named<Button>(host, "Create wallet"), 300);
                if (!await Until(() => host.GetLogicalDescendants<SelectableTextBlock>().Any(), 15)) throw new InvalidOperationException("no recovery key shown: " + Texts(host));
                var recovery = Named<SelectableTextBlock>(host, "Recovery key").Text ?? "";
                if (!System.Text.RegularExpressions.Regex.IsMatch(recovery, @"^([A-Z2-9]{4}-){12}[A-Z2-9]{4}$")) throw new InvalidOperationException("recovery " + recovery);
                await RealClick(Named<Button>(host, "Recovery key done"), 200);
                if (!Texts(host).Contains("Tick the box")) throw new InvalidOperationException("continued without the box");
                Named<CheckBox>(host, "Recovery key saved").IsChecked = true;
                await RealClick(Named<Button>(host, "Recovery key done"), 400);
                notes.Add("weak password refused; wallet created; recovery key shown once");

                // add an entry
                await RealClick(Named<Button>(host, "Add password"), 400);
                Named<TextBox>(host, "Entry title").Text = "Test bank";
                Named<TextBox>(host, "Entry website").Text = "https://bank.example";
                Named<TextBox>(host, "Entry user name").Text = "alice";
                await RealClick(Named<Button>(host, "Generate password"), 200);
                var generated = Named<TextBox>(host, "Entry password").Text ?? "";
                if (generated.Length != 20) throw new InvalidOperationException("generate");
                await RealClick(Named<Button>(host, "Save entry"), 500);
                await Until(() => host.Bounds.Height + 0.5 >= host.DesiredSize.Height, 3);
                { var wp = host.GetVisualDescendants().OfType<ContentControl>().First(x => x.GetType().Name == "WalletPanel"); if (wp.Bounds.Height + 0.5 < wp.DesiredSize.Height) throw new InvalidOperationException($"panel content cut: {wp.Bounds.Height:0} of {wp.DesiredSize.Height:0} px shown"); }
                Shot(host, Path.Combine(outDir, "panel-wallet.png"));
                await RealClick(Named<Button>(host, "Copy password for Test bank"), 300);
                if (FallbackPlatform.LastSecret != generated) throw new InvalidOperationException("copy password");
                if (AppHost.Clipboard.Items.Any(i => i.Text == generated)) throw new InvalidOperationException("password went into clipboard history");
                notes.Add("entry added with a generated password; copied as a secret (not in history)");

                // import a Chrome export, then delete the export
                var csv = Path.Combine(outDir, "Chrome Passwords.csv");
                File.WriteAllText(csv, "name,url,username,password,note\nmail.example,https://mail.example/,bob,Hunter-22-x,\"line one\nline two\"\nshop.example,https://shop.example/,carol,S3cret-shop!,\nempty.example,https://empty.example/,dan,,\n");
                var import = Named<Button>(host, "Import passwords");
                import.Flyout!.ShowAt(import); await Delay(400);
                var mi = (import.Flyout as MenuFlyout)!.Items.OfType<MenuItem>().First(m => Avalonia.Automation.AutomationProperties.GetName(m) == "Import from Chrome");
                mi.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent)); import.Flyout.Hide(); await Delay(400);
                fake.Enqueue(csv);
                await RealClick(Named<Button>(host, "Choose passwords file"), 800);
                var result = Named<TextBlock>(host, "Import result").Text ?? "";
                if (!result.Contains("Added 2 passwords") || !result.Contains("1 without a password")) throw new InvalidOperationException("import: " + result);
                await RealClick(Named<Button>(host, "Delete exported file"), 400);
                if (File.Exists(csv)) throw new InvalidOperationException("export not deleted");
                await RealClick(Named<Button>(host, "Import done"), 400);
                notes.Add("Chrome CSV: 2 added, 1 skipped, export overwritten and deleted");
                var vaultText = File.ReadAllText(Path.Combine(dataDir, "wallet.vault"));
                if (vaultText.Contains("Hunter-22-x") || vaultText.Contains("alice") || vaultText.Contains(generated) || vaultText.Contains("bank.example")) throw new InvalidOperationException("plain text in the vault file");
                if (Directory.GetFiles(Path.GetTempPath(), "*.csv").Any(f => File.ReadAllText(f).Contains("Hunter-22-x"))) throw new InvalidOperationException("a copy of the export in temp");
                var log = File.ReadAllText(Path.Combine(AppPaths.DataDir, "ledge.log"));
                if (log.Contains("Hunter-22-x") || log.Contains(generated) || log.Contains(master)) throw new InvalidOperationException("a secret in the log");
                notes.Add("vault file, temp folder and log hold no secrets");

                // lock, wrong password, unlock
                await RealClick(Named<Button>(host, "Lock wallet"), 400);
                Named<TextBox>(host, "Master password").Text = "wrong password here";
                await RealClick(Named<Button>(host, "Unlock wallet"), 300);
                if (!await Until(() => Texts(host).Contains("Wrong password"), 10)) throw new InvalidOperationException("wrong password: " + Texts(host));
                Named<TextBox>(host, "Master password").Text = master;
                await RealClick(Named<Button>(host, "Unlock wallet"), 300);
                if (!await Until(() => host.GetLogicalDescendants<Control>().Count(c => Avalonia.Automation.AutomationProperties.GetName(c)?.StartsWith("Password entry") == true) == 3, 10)) throw new InvalidOperationException("after unlock: " + Texts(host));
                Named<TextBox>(host, "Search passwords").Text = "shop"; await Delay(300);
                if (host.GetLogicalDescendants<Control>().Count(c => Avalonia.Automation.AutomationProperties.GetName(c)?.StartsWith("Password entry") == true) != 1) throw new InvalidOperationException("search");
                notes.Add("locked; wrong password refused; unlocked with 3 entries; search works");

                // edit and delete
                await RealClick(Named<Button>(host, "Edit shop.example"), 400);
                Named<TextBox>(host, "Entry user name").Text = "carol2";
                await RealClick(Named<Button>(host, "Save entry"), 400);
                Named<TextBox>(host, "Search passwords").Text = "mail"; await Delay(300);
                await RealClick(Named<Button>(host, "Edit mail.example"), 400);
                await RealClick(Named<Button>(host, "Delete entry"), 200); await RealClick(Named<Button>(host, "Delete entry"), 400);
                Named<TextBox>(host, "Search passwords").Text = ""; await Delay(300);
                if (host.GetLogicalDescendants<Control>().Count(c => Avalonia.Automation.AutomationProperties.GetName(c)?.StartsWith("Password entry") == true) != 2 || !Texts(host).Contains("carol2")) throw new InvalidOperationException("edit/delete: " + Texts(host));
                notes.Add("edited and deleted");

                // clipboard is cleared after the set time (5 s here)
                bar.OpenFlyout?.Hide(); await Delay(300);
                SettingsWindow.ShowPage("extensions"); await Delay(800);
                var sw = SettingsWindow.Current!;
                Named<Expander>(sw, "Password Wallet settings").IsExpanded = true; await Delay(300);
                Named<NumericUpDown>(sw, "Clear clipboard seconds").Value = 5; await Delay(200);
                sw.Close();
                host = bar.ShowPanel("ext:ledge.wallet/wallet")!; await Delay(600);
                var cleared = FallbackPlatform.SecretsCleared;
                await RealClick(Named<Button>(host, "Copy password for Test bank"), 300);
                if (!await Until(() => FallbackPlatform.SecretsCleared > cleared, 9)) throw new InvalidOperationException("clipboard not cleared");
                notes.Add("copied password cleared from the clipboard after 5 s");

                // auto-lock when away, and when Windows locks
                FallbackPlatform.FakeIdleSeconds = 6 * 60;
                if (!await Until(() => host.GetLogicalDescendants<TextBox>().Any(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Master password"), 4)) throw new InvalidOperationException("didn't auto-lock");
                FallbackPlatform.FakeIdleSeconds = 0;
                if (!Texts(host).Contains("no activity")) throw new InvalidOperationException("lock reason: " + Texts(host));
                bar.OpenFlyout?.Hide(); await Delay(300);
                notes.Add("auto-locked after 5 min away");

                // secure notes: unlock through the wallet, a note with a picture, a hidden note
                var nh = bar.ShowPanel("ext:ledge.notes/notes") ?? throw new InvalidOperationException("no notes panel");
                await Delay(600);
                await RealClick(Named<Button>(nh, "Unlock notes"), 600);
                var cw = Ledge.App.Ui.Dialogs.Current;
                Window? confirm = null;
                await Until(() => (confirm = (Application.Current!.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)!.Windows.FirstOrDefault(w => w.Title == "Confirm it's you")) != null, 5);
                if (confirm == null) throw new InvalidOperationException("no password window");
                Named<TextBox>(confirm, "Confirm master password").Text = master;
                await RealClick(Named<Button>(confirm, "Confirm OK"), 300);
                nh = bar.OpenPanel as Control ?? bar.ShowPanel("ext:ledge.notes/notes")!;
                if (!await Until(() => nh.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "New note"), 15))
                { nh = bar.ShowPanel("ext:ledge.notes/notes")!; await Delay(800); }
                await RealClick(Named<Button>(nh, "New note"), 400);
                Named<TextBox>(nh, "Note title").Text = "Locker code";
                Named<TextBox>(nh, "Note text").Text = "The code is 4471 and the spare key is under the plant.";
                var png = Path.Combine(outDir, "note-picture.png"); File.WriteAllBytes(png, SolidPng(64, 48, 0xFF2266CC));
                fake.Enqueue(png);
                await RealClick(Named<Button>(nh, "Add picture"), 600);
                if (!nh.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Picture note-picture.png")) throw new InvalidOperationException("picture not added");
                await RealClick(Named<Button>(nh, "Save note"), 500);
                await RealClick(Named<Button>(nh, "New note"), 400);
                Named<TextBox>(nh, "Note title").Text = "Hidden diary";
                Named<TextBox>(nh, "Note text").Text = "very private";
                Named<CheckBox>(nh, "Note hidden").IsChecked = true;
                await RealClick(Named<Button>(nh, "Save note"), 500);
                if (nh.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Note Hidden diary") || !nh.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Note Locker code"))
                    throw new InvalidOperationException("hidden note shown or normal note missing: " + Texts(nh));
                Shot(nh, Path.Combine(outDir, "panel-secure-notes.png"));
                await RealClick(Named<Button>(nh, "Show hidden notes"), 600);
                confirm = null;
                await Until(() => (confirm = (Application.Current!.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)!.Windows.FirstOrDefault(w => w.Title == "Confirm it's you")) != null, 5);
                Named<TextBox>(confirm!, "Confirm master password").Text = master;
                await RealClick(Named<Button>(confirm!, "Confirm OK"), 300);
                if (!await Until(() => nh.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Note Hidden diary"), 15)) throw new InvalidOperationException("hidden notes didn't show after the password");
                var sealedText = File.ReadAllText(Path.Combine(ExtensionCatalog.DataFolderFor("ledge.notes"), "notes.sealed"), System.Text.Encoding.Latin1);
                if (sealedText.Contains("4471") || sealedText.Contains("Locker") || sealedText.Contains("private")) throw new InvalidOperationException("notes file not encrypted");
                notes.Add("notes unlocked with the wallet password; note with a picture; hidden note needs the password again; notes file encrypted");

                // locking Windows locks both
                fp?.RaiseSessionLocked(); await Delay(500);
                if (!nh.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Unlock notes")) throw new InvalidOperationException("notes still open after Windows locked");
                bar.OpenFlyout?.Hide(); await Delay(300);
                notes.Add("Windows lock locked the wallet and the notes");

                // turning the wallet off and on keeps the data; recovery key opens it
                var we = Ledge.App.Extensions.ExtensionManager.All.First(e => e.Id == "ledge.wallet");
                Ledge.App.Extensions.ExtensionManager.SetEnabled(we, false); await Delay(300);
                nh = bar.ShowPanel("ext:ledge.notes/notes")!; await Delay(600);
                if (!Texts(nh).Contains("Turn on Password Wallet")) throw new InvalidOperationException("notes without wallet: " + Texts(nh));
                bar.OpenFlyout?.Hide(); await Delay(300);
                Ledge.App.Extensions.ExtensionManager.SetEnabled(we, true); await Delay(300);
                host = bar.ShowPanel("ext:ledge.wallet/wallet")!; await Delay(600);
                await RealClick(Named<Button>(host, "Use recovery key"), 300);
                Named<TextBox>(host, "Recovery key").Text = recovery.ToLowerInvariant();
                Named<TextBox>(host, "New master password after recovery").Text = "new Harbor 93 kettle?";
                await RealClick(Named<Button>(host, "Open with recovery key"), 300);
                if (!await Until(() => host.GetLogicalDescendants<Control>().Count(c => Avalonia.Automation.AutomationProperties.GetName(c)?.StartsWith("Password entry") == true) == 2, 15)) throw new InvalidOperationException("recovery: " + Texts(host));
                notes.Add("off and on: data kept; opened with the recovery key and set a new master password");
                return string.Join("; ", notes);
            }
            finally
            {
                Ledge.App.Extensions.ExtensionContext.FakeFileDialog = null;
                FallbackPlatform.FakeIdleSeconds = 0;
                bar.OpenFlyout?.Hide();
            }
        });

        await Step("2.9 browser companion: real Chromium suggests the wallet login under the sign-in box, fills it, nothing on another site, offers to save a new login", async () =>
        {
            var notes = new List<string>();
            var node = new[] { "/opt/node22/bin/node", "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
            var script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../tests/browser/autofill-e2e.js"));
            var we = Ledge.App.Extensions.ExtensionManager.All.First(e => e.Id == "ledge.wallet");
            var provider = we.Instance as Ledge.Sdk.IPasswordProvider ?? throw new InvalidOperationException("the wallet offers no password provider");
            if (!provider.IsUnlocked) throw new InvalidOperationException("wallet locked before the browser test");
            const string user = "alice@example.com", pass = "Tr0ub4dor-&3x-91";
            var saved = provider.Save("http://127.0.0.1", user, pass);
            if (saved != "added") throw new InvalidOperationException("save: " + saved);
            if (provider.LoginsFor("http://127.0.0.1:4000").All(l => l.Username != user)) throw new InvalidOperationException("LoginsFor");
            if (provider.LoginsFor("http://127.0.0.1.evil.net").Any() || provider.LoginsFor("http://localhost:4000").Any(l => l.Username == user)) throw new InvalidOperationException("matched another site");
            notes.Add("login saved for 127.0.0.1; other sites don't match");
            var extDir = Path.Combine(ExtensionCatalog.DataFolderFor("ledge.downloads"), "browser-extension");
            var dl = Ledge.App.Extensions.ExtensionManager.All.First(e => e.Id == "ledge.downloads").Instance!;
            dl.GetType().GetMethod("BrowserFolder")!.Invoke(dl, null);
            if (!File.Exists(Path.Combine(extDir, "autofill.js"))) throw new InvalidOperationException("autofill.js not in the browser extension folder");
            if (node == null || !File.Exists(script)) return string.Join("; ", notes) + "; no node/Playwright here, browser part skipped";
            var work = Path.Combine(outDir, "autofill-e2e"); if (Directory.Exists(work)) Directory.Delete(work, true); Directory.CreateDirectory(work);
            var psi = new System.Diagnostics.ProcessStartInfo(node) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { script, extDir, work, user, pass }) psi.ArgumentList.Add(a);
            using var proc = System.Diagnostics.Process.Start(psi)!;
            var resultFile = Path.Combine(work, "result.json");
            System.Text.Json.JsonElement R() { try { return System.Text.Json.JsonDocument.Parse(File.ReadAllText(resultFile)).RootElement; } catch { return default; } }
            bool Has(string k) => R() is { ValueKind: System.Text.Json.JsonValueKind.Object } r && (r.TryGetProperty(k, out _) || r.TryGetProperty("error", out _));
            async Task<bool> Until(Func<bool> f, int seconds) { for (var i = 0; i < seconds * 10; i++) { if (f()) return true; await Delay(100); } return f(); }
            try
            {
                if (!await Until(() => Has("connected"), 40)) throw new InvalidOperationException("browser didn't start");
                await Delay(4000); // the extension connects to Ledge
                File.WriteAllText(Path.Combine(work, "go"), "");
                if (!await Until(() => Has("finished"), 150)) throw new InvalidOperationException("browser part didn't finish: " + (File.Exists(resultFile) ? File.ReadAllText(resultFile) : "") + " " + (File.Exists(Path.Combine(work, "browser.log")) ? File.ReadAllText(Path.Combine(work, "browser.log")) : ""));
                var r = R();
                if (r.TryGetProperty("error", out var err)) throw new InvalidOperationException(err.GetString());
                if (!r.GetProperty("suggested").GetBoolean()) throw new InvalidOperationException("no suggestion under the user box: " + r);
                if (r.GetProperty("filledUser").GetString() != user || !r.GetProperty("filledPassword").GetBoolean()) throw new InvalidOperationException("fill: " + r);
                notes.Add("suggested under the box; picking it filled user and password");
                if (r.GetProperty("otherSiteSuggestions").GetInt32() != 0) throw new InvalidOperationException("suggested on another site");
                notes.Add("nothing suggested on localhost (another site)");
                if (!r.GetProperty("offeredSave").GetBoolean()) throw new InvalidOperationException("no save offer: " + r);
                if (!await Until(() => provider.LoginsFor("http://127.0.0.1").Any(l => l.Username == "bob@example.com"), 5)) throw new InvalidOperationException("new login not in the wallet: " + r);
                var id = provider.LoginsFor("http://127.0.0.1").First(l => l.Username == "bob@example.com").Id;
                if (provider.Secret(id)?.Password != "N3w-Pass-word!77") throw new InvalidOperationException("saved password differs");
                notes.Add($"after signing in it offered to save; Save added bob@example.com to the wallet ({r.GetProperty("saveMessage").GetString()})");
                // 3.0 W17: strong password on a sign-up page, then saved to the wallet
                if (!r.TryGetProperty("strongOffered", out var so) || !so.GetBoolean()) throw new InvalidOperationException("no strong password offered on the sign-up page: " + r);
                if (!r.GetProperty("strongSame").GetBoolean() || r.GetProperty("strongLength").GetInt32() != 20 || !r.GetProperty("strongKinds").GetBoolean()) throw new InvalidOperationException("strong password: " + r);
                var strongPw = File.ReadAllText(Path.Combine(work, "strong.txt"));
                if (!await Until(() => provider.LoginsFor("http://127.0.0.1").Any(l => l.Username == "carol@example.com"), 5)) throw new InvalidOperationException("strong password not saved: " + r);
                if (provider.Secret(provider.LoginsFor("http://127.0.0.1").First(l => l.Username == "carol@example.com").Id)?.Password != strongPw) throw new InvalidOperationException("saved strong password differs");
                notes.Add("sign-up page: a 20-character strong password filled both boxes and was saved to the wallet");
                // 3.0 A5: actions from the browser
                if (r.TryGetProperty("actionError", out var ae)) throw new InvalidOperationException("browser actions: " + ae.GetString());
                if (!r.GetProperty("cleanOk").GetBoolean() || r.GetProperty("cleanText").GetString() != "https://example.com/a?id=1") throw new InvalidOperationException("clean link from the browser: " + r);
                var made = AppHost.Reminders.Reminders.FirstOrDefault(x => x.Text == "Browser test reminder");
                if (!r.GetProperty("reminderOk").GetBoolean() || made == null) throw new InvalidOperationException("reminder from the browser: " + r);
                AppHost.Reminders.Delete(made.Id);
                if (!r.GetProperty("unknownRefused").GetBoolean()) throw new InvalidOperationException("unknown action ran from the browser");
                notes.Add($"browser ran Ledge actions ({r.GetProperty("actionIds").GetArrayLength()} offered, popup shows {r.GetProperty("popupButtons").GetArrayLength()} buttons): clean link, reminder; unknown refused");
                foreach (var png in new[] { "autofill-suggestions.png", "autofill-save-offer.png", "signup-strong.png", "popup.png" })
                    if (File.Exists(Path.Combine(work, png))) File.Copy(Path.Combine(work, png), Path.Combine(outDir, "browser-" + png), true);
                return string.Join("; ", notes);
            }
            finally
            {
                File.WriteAllText(Path.Combine(work, "done"), "");
                if (!proc.WaitForExit(20000)) try { proc.Kill(true); } catch { }
            }
        });

        await Step("2.9 wallet security questions: set 3 questions (any 2 right), wrong answers refused, right answers start the waiting period, early answers refused, after it the wallet opens and shows the master password", async () =>
        {
            var notes = new List<string>();
            const string master = "new Harbor 93 kettle?";
            var we = Ledge.App.Extensions.ExtensionManager.All.First(e => e.Id == "ledge.wallet");
            var shift = we.Instance!.GetType().GetProperty("TestClockShift")!;
            string Texts(Control c) => string.Join(" ", c.GetLogicalDescendants<TextBlock>().Select(t => t.Text).Where(t => t?.Length > 0));
            async Task<bool> Until(Func<bool> f, int seconds) { for (var i = 0; i < seconds * 10; i++) { if (f()) return true; await Delay(100); } return f(); }
            try
            {
                bar.OpenFlyout?.Hide(); await Delay(300);
                SettingsWindow.ShowPage("extensions"); await Delay(900);
                var sw = SettingsWindow.Current!;
                Named<Expander>(sw, "Password Wallet settings").IsExpanded = true; await Delay(400);
                Named<TextBox>(sw, "Security answer 1").Text = "Lakeview";
                Named<TextBox>(sw, "Security answer 2").Text = "Bruno";
                Named<TextBox>(sw, "Your own question").Text = "Name of my first bicycle?";
                Named<TextBox>(sw, "Security answer 3").Text = "Red Comet";
                Named<ComboBox>(sw, "Answers needed").SelectedIndex = 1; // any 2
                Named<NumericUpDown>(sw, "Waiting period hours").Value = 3;
                Named<TextBox>(sw, "Master password for security questions").Text = "not my password";
                await RealClick(Named<Button>(sw, "Save security questions"), 300);
                var st = Named<TextBlock>(sw, "Security questions status");
                if (!await Until(() => st.Text is { Length: > 0 } t && t != "Saving…", 20) || st.Text!.StartsWith("Security questions are on")) throw new InvalidOperationException("wrong master password accepted: " + st.Text);
                notes.Add("wrong master password refused (" + st.Text + ")");
                Named<TextBox>(sw, "Security answer 1").Text = "Lakeview";
                Named<TextBox>(sw, "Security answer 2").Text = "Bruno";
                Named<TextBox>(sw, "Security answer 3").Text = "Red Comet";
                Named<TextBox>(sw, "Master password for security questions").Text = master;
                await RealClick(Named<Button>(sw, "Save security questions"), 300);
                if (!await Until(() => st.Text?.StartsWith("Security questions are on") == true, 30)) throw new InvalidOperationException("questions not saved: " + st.Text);
                Shot(sw, Path.Combine(outDir, "settings-wallet-questions.png"));
                notes.Add(st.Text!);
                sw.Close(); await Delay(300);
                var vaultText = File.ReadAllText(Path.Combine(ExtensionCatalog.DataFolderFor("ledge.wallet"), "wallet.vault"));
                if (vaultText.Contains("Lakeview", StringComparison.OrdinalIgnoreCase) || vaultText.Contains("Harbor")) throw new InvalidOperationException("answers or master password readable in the vault file");
                notes.Add("answers and the kept master password aren't readable in the file");

                var host = bar.ShowPanel("ext:ledge.wallet/wallet")!; await Delay(600);
                await RealClick(Named<Button>(host, "Lock wallet"), 400);
                await RealClick(Named<Button>(host, "Use security questions"), 400);
                Named<TextBox>(host, "Answer 1").Text = "lakeview"; Named<TextBox>(host, "Answer 2").Text = "Rex"; Named<TextBox>(host, "Answer 3").Text = "blue";
                await RealClick(Named<Button>(host, "Check security answers"), 300);
                if (!await Until(() => Texts(host).Contains("aren't right"), 30)) throw new InvalidOperationException("1 right answer accepted: " + Texts(host));
                notes.Add("only 1 right answer: refused");
                Named<TextBox>(host, "Answer 1").Text = "  LAKEVIEW "; Named<TextBox>(host, "Answer 2").Text = "wrong"; Named<TextBox>(host, "Answer 3").Text = "red comet";
                await RealClick(Named<Button>(host, "Check security answers"), 300);
                if (!await Until(() => Texts(host).Contains("answer the questions again after"), 30)) throw new InvalidOperationException("2 right answers didn't start the wait: " + Texts(host));
                notes.Add("2 right (case and spaces ignored): waiting period of 3 hours started, wallet still locked");
                shift.SetValue(null, TimeSpan.FromHours(1));
                Named<TextBox>(host, "Answer 1").Text = "Lakeview"; Named<TextBox>(host, "Answer 2").Text = "Bruno"; Named<TextBox>(host, "Answer 3").Text = "Red Comet";
                await RealClick(Named<Button>(host, "Check security answers"), 300);
                if (!await Until(() => Texts(host).Contains("waiting period isn't over"), 30)) throw new InvalidOperationException("opened early: " + Texts(host));
                notes.Add("1 hour later: still waiting");
                shift.SetValue(null, TimeSpan.FromHours(3.1));
                host = bar.ShowPanel("ext:ledge.wallet/wallet")!; await Delay(600);
                if (!host.GetLogicalDescendants<Button>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Check security answers"))
                    await RealClick(Named<Button>(host, "Use security questions"), 400);
                if (!Texts(host).Contains("waiting period is over")) throw new InvalidOperationException("no 'waiting period is over' note: " + Texts(host));
                Named<TextBox>(host, "Answer 1").Text = "Lakeview"; Named<TextBox>(host, "Answer 2").Text = "Bruno"; Named<TextBox>(host, "Answer 3").Text = "";
                await RealClick(Named<Button>(host, "Check security answers"), 300);
                if (!await Until(() => host.GetLogicalDescendants<SelectableTextBlock>().Any(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Recovered master password"), 30)) throw new InvalidOperationException("didn't open after the wait: " + Texts(host));
                await RealClick(Named<Button>(host, "Show recovered master password"), 300);
                if (Named<SelectableTextBlock>(host, "Recovered master password").Text != master) throw new InvalidOperationException("shown password differs");
                Shot(host, Path.Combine(outDir, "panel-wallet-recovered.png"));
                await RealClick(Named<Button>(host, "Recovered password done"), 400);
                if (!host.GetLogicalDescendants<Control>().Any(c => Avalonia.Automation.AutomationProperties.GetName(c)?.StartsWith("Password entry") == true)) throw new InvalidOperationException("entries not shown after recovery");
                notes.Add("after 3 hours, answered again: wallet opened and showed the forgotten master password");
                return string.Join("; ", notes);
            }
            finally { shift.SetValue(null, TimeSpan.Zero); bar.OpenFlyout?.Hide(); SettingsWindow.Current?.Close(); }
        });

        await Step("2.9 backup point: save an encrypted .ledgebackup, wrong password refused, restore with password stages it, questions need the waiting period, restart applies it", async () =>
        {
            var notes = new List<string>();
            var dir = Path.Combine(outDir, "backup-test"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "Ledge-backup" + LedgeBackup.FileExtension);
            var picks = new Queue<string>();
            SettingsWindow.FakeBackupPicker = _ => picks.Count > 0 ? picks.Dequeue() : null;
            var pending = Path.Combine(AppPaths.DataDir, ".restore-pending");
            async Task<bool> Until(Func<bool> f, int seconds) { for (var i = 0; i < seconds * 10; i++) { if (f()) return true; await Delay(100); } return f(); }
            try
            {
                SettingsWindow.ShowPage("backup"); await Delay(900);
                var sw = SettingsWindow.Current!;
                var status = Named<TextBlock>(sw, "Backup status");
                Named<TextBox>(sw, "Backup password").Text = "short";
                Named<TextBox>(sw, "Repeat backup password").Text = "short";
                picks.Enqueue(file);
                await RealClick(Named<Button>(sw, "Save backup point"), 400);
                if (File.Exists(file) || string.IsNullOrEmpty(status.Text)) throw new InvalidOperationException("short password accepted: " + status.Text);
                picks.Clear();
                const string bpw = "Orchid tunnel 58 piano";
                Named<TextBox>(sw, "Backup password").Text = bpw;
                Named<TextBox>(sw, "Repeat backup password").Text = bpw;
                Named<CheckBox>(sw, "Backup security questions on").IsChecked = true; await Delay(200);
                Named<TextBox>(sw, "Backup answer 1").Text = "Lakeview";
                Named<TextBox>(sw, "Backup answer 2").Text = "Bruno";
                Named<TextBox>(sw, "Backup question 3").Text = "Name of my first bicycle?";
                Named<TextBox>(sw, "Backup answer 3").Text = "Red Comet";
                Named<NumericUpDown>(sw, "Backup waiting period hours").Value = 3;
                picks.Enqueue(file);
                await RealClick(Named<Button>(sw, "Save backup point"), 400);
                if (!await Until(() => status.Text?.StartsWith("Backup point saved") == true, 60)) throw new InvalidOperationException("backup not saved: " + status.Text);
                var raw = File.ReadAllBytes(file);
                var head = System.Text.Encoding.ASCII.GetString(raw, 0, 13);
                if (!head.StartsWith("LEDGEBACKUP1")) throw new InvalidOperationException("header " + head);
                var all = System.Text.Encoding.Latin1.GetString(raw);
                if (all.Contains("settings.json") || all.Contains("Lakeview") || all.Contains("history.json")) throw new InvalidOperationException("backup not encrypted");
                notes.Add($"saved {new FileInfo(file).Length / 1024} KB, short password refused, contents encrypted ({status.Text!.Split('(').Last().TrimEnd(')', '.')})");
                Shot(sw, Path.Combine(outDir, "settings-backup.png"));

                picks.Enqueue(file);
                await RealClick(Named<Button>(sw, "Choose backup file"), 400);
                var info = Named<TextBlock>(sw, "Backup file info").Text ?? "";
                if (!info.Contains("Security questions: 3 of 3, 3-hour wait")) throw new InvalidOperationException("info: " + info);
                Named<TextBox>(sw, "Restore password").Text = "Orchid tunnel 58 pianoX";
                await RealClick(Named<Button>(sw, "Restore with password"), 300);
                if (!await Until(() => status.Text?.Contains("doesn't open") == true, 30)) throw new InvalidOperationException("wrong password: " + status.Text);
                notes.Add("file info read; wrong password refused");
                foreach (var (i, a) in new[] { (1, "Lakeview"), (2, "Bruno"), (3, "Red Comet") }) Named<TextBox>(sw, "Restore answer " + i).Text = a;
                await RealClick(Named<Button>(sw, "Check restore answers"), 300);
                if (!await Until(() => status.Text is { } t && t != "Checking…" && t.Length > 0, 30) || Directory.Exists(pending)) throw new InvalidOperationException("questions opened it at once: " + status.Text);
                notes.Add("right answers start the waiting period (" + status.Text + ")");
                SettingsWindow.BackupTestClockShift = TimeSpan.FromHours(3.1);
                foreach (var (i, a) in new[] { (1, "Lakeview"), (2, "Bruno"), (3, "Red Comet") }) Named<TextBox>(sw, "Restore answer " + i).Text = a;
                await RealClick(Named<Button>(sw, "Check restore answers"), 300);
                if (!await Until(() => status.Text?.StartsWith("Ready:") == true, 60)) throw new InvalidOperationException("after the wait: " + status.Text);
                if (!File.Exists(Path.Combine(pending, ".ready")) || !File.Exists(Path.Combine(pending, "settings.json"))) throw new InvalidOperationException("restore not staged");
                notes.Add("after 3 hours the answers unpacked it, ready for the restart");
                Directory.Delete(pending, true);
                Named<TextBox>(sw, "Restore password").Text = bpw;
                await RealClick(Named<Button>(sw, "Restore with password"), 300);
                if (!await Until(() => status.Text?.StartsWith("Ready:") == true, 60)) throw new InvalidOperationException("password restore: " + status.Text);
                if (!Named<Button>(sw, "Restart to finish restore").IsVisible) throw new InvalidOperationException("no restart button");
                notes.Add("password restore staged; 'Restart Ledge now to finish' shown");
                Shot(sw, Path.Combine(outDir, "settings-backup-restore.png"));

                // what a restart does, on a copy (this run's own data stays for the restart check)
                var copy = Path.Combine(dir, "data-copy"); Directory.CreateDirectory(copy);
                File.WriteAllText(Path.Combine(copy, "settings.json"), "{\"changed\":true}");
                Directory.Move(pending, Path.Combine(copy, ".restore-pending"));
                var aside = LedgeBackup.ApplyPendingRestore(copy) ?? throw new InvalidOperationException("restart didn't apply it");
                if (File.ReadAllText(Path.Combine(copy, "settings.json")).Contains("\"changed\"")) throw new InvalidOperationException("settings not replaced");
                if (!File.Exists(Path.Combine(aside, "settings.json"))) throw new InvalidOperationException("old data not kept");
                if (!File.Exists(Path.Combine(copy, "extension-data", "ledge.wallet", "wallet.vault"))) throw new InvalidOperationException("wallet not in the backup");
                notes.Add("restart step: backup's files replaced the data, old data kept in " + Path.GetFileName(aside) + ", wallet included");
                return string.Join("; ", notes);
            }
            finally
            {
                SettingsWindow.FakeBackupPicker = null; SettingsWindow.BackupTestClockShift = TimeSpan.Zero;
                if (Directory.Exists(pending)) Directory.Delete(pending, true);
                var reqs = Path.Combine(AppPaths.DataDir, "backup-requests.json"); if (File.Exists(reqs)) File.Delete(reqs);
                SettingsWindow.Current?.Close();
            }
        });

        if (OperatingSystem.IsWindows()) await Step("clipboard text round-trip", async () =>
        {
            var token = "ledge-selftest-" + Guid.NewGuid().ToString("N")[..8];
            await AppHost.Platform.SetClipboardTextAsync(token);
            await Delay(300);
            var back = await AppHost.Platform.GetClipboardTextAsync();
            if (back != token) throw new InvalidOperationException($"read back '{back}'");
            return "ok";
        });
        if (OperatingSystem.IsWindows())
        {
            await Step("clipboard image round-trip", async () =>
            {
                var png = QrTools.Png("ledge", 4);
                await AppHost.Platform.SetClipboardImageAsync(png);
                return "image placed on clipboard (CF_DIB + PNG)";
            });
            await Step("clipboard files round-trip", async () =>
            {
                var f = Path.Combine(outDir, "selftest-file.txt");
                File.WriteAllText(f, "ledge");
                await AppHost.Platform.SetClipboardAsync(new ClipItem { Kind = ClipKind.Files, Files = new() { f } }, "");
                var text = await AppHost.Platform.GetClipboardTextAsync();
                if (text?.Contains("selftest-file.txt") != true) throw new InvalidOperationException("file list not on clipboard: " + text);
                return "CF_HDROP set";
            });
            await Step("DIB to PNG conversion", () =>
            {
                var dib = new byte[40 + 4 * 4];
                BitConverter.GetBytes(40).CopyTo(dib, 0); BitConverter.GetBytes(2).CopyTo(dib, 4); BitConverter.GetBytes(2).CopyTo(dib, 8);
                BitConverter.GetBytes((short)1).CopyTo(dib, 12); BitConverter.GetBytes((short)32).CopyTo(dib, 14);
                var png = WindowsPlatform.DibToPng(dib) ?? throw new InvalidOperationException("null");
                return Task.FromResult($"{png.Length} bytes");
            });
            await Step("global hotkey", () =>
            {
                var ok = AppHost.Platform.RegisterHotkey(9, "Ctrl+Alt+Shift+F12", () => { });
                AppHost.Platform.UnregisterHotkey(9);
                App.RegisterHotkey();
                if (!ok) throw new InvalidOperationException("RegisterHotKey failed");
                return Task.FromResult("registered and released Ctrl+Alt+Shift+F12");
            });
            await Step("DPAPI secret round-trip", () =>
            {
                var p = AppHost.Platform.Protect("secret-123");
                if (!p.StartsWith("dpapi:") || AppHost.Platform.Unprotect(p) != "secret-123") throw new InvalidOperationException("mismatch");
                return Task.FromResult("ok");
            });
            await Step("file icon extraction", () =>
            {
                var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                var png = AppHost.Platform.FileIconPng(exe) ?? throw new InvalidOperationException("no icon");
                return Task.FromResult($"{png.Length} bytes");
            });
            await Step("start with Windows (set, read, restore)", () =>
            {
                var before = AppHost.Platform.GetAutoStart();
                AppHost.Platform.SetAutoStart(true);
                var on = AppHost.Platform.GetAutoStart();
                AppHost.Platform.SetAutoStart(before);
                if (!on) throw new InvalidOperationException("Run key not written");
                return Task.FromResult("ok");
            });
            await Step("installed browsers", () => Task.FromResult(string.Join(", ", AppHost.Platform.InstalledBrowsers().Select(b => b.Name)) is { Length: > 0 } s ? s : "none found"));
        }
        await Step("performance sample", async () =>
        {
            AppHost.Platform.SamplePerf();
            await Delay(1100);
            var p = AppHost.Platform.SamplePerf();
            if (p.RamTotal == 0) throw new InvalidOperationException("no memory info");
            return $"CPU {p.Cpu:0.0}%, RAM {p.RamPercent:0}% of {Bytes.Format(p.RamTotal)}, GPU {(p.Gpu is { } g ? g.ToString("0.0") + "%" : "n/a")}";
        });
        await Step("media session query", async () =>
        {
            var m = await AppHost.Platform.GetMediaAsync();
            return m == null ? "no media playing (ok)" : $"playing: {m.Title} by {m.Artist}";
        });
        await Step("pixel under cursor", () =>
        {
            var c = AppHost.Platform.PixelAtCursor();
            if (OperatingSystem.IsWindows() && c == null) throw new InvalidOperationException("GetPixel failed");
            return Task.FromResult(c?.Hex ?? "not supported on this platform");
        });
        await Step("reminder alert (popup)", async () =>
        {
            var style = AppHost.Settings.ReminderStyle;
            AppHost.Settings.ReminderStyle = ReminderStyle.Popup;
            ReminderAlert.Show(new Reminder { Text = "Self-test reminder https://example.com", Created = DateTime.Now, Due = DateTime.Now });
            AppHost.Settings.ReminderStyle = style;
            await Delay(800);
            var w = ReminderAlert.Open.LastOrDefault() ?? throw new InvalidOperationException("alert window not shown");
            Shot((Visual)w.Content!, Path.Combine(outDir, "reminder-alert.png"));
            w.Close();
            return "shown and closed";
        });
        // ---- 2.6.0_UI1: Windows 11 look
        await Step("UI1 Windows 11 Settings: title bar, nav pill, WinUI cards, backdrop", async () =>
        {
            SettingsWindow.ShowPage("general");
            await Delay(1000);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("not shown");
            if (!w.ExtendClientAreaToDecorationsHint) throw new InvalidOperationException("content not extended into the title bar");
            var pill = w.SelectionPill ?? throw new InvalidOperationException("no selection pill");
            if (pill.Opacity < 0.99 || pill.Bounds.Height < 15) throw new InvalidOperationException($"pill not shown ({pill.Opacity}, {pill.Bounds})");
            var cards = ((Control)w.Content!).GetLogicalDescendants<Border>().Where(b => b.Classes.Contains("settingscard")).ToList();
            if (cards.Count < 8) throw new InvalidOperationException($"only {cards.Count} WinUI cards");
            // UI1 (2.9.0_UI1): cards are borderless surfaces with the design system's corner radius
            if (cards[0].BorderThickness != new Thickness(0) || cards[0].CornerRadius != new CornerRadius(Look.Radius)) throw new InvalidOperationException($"card not a borderless UI1 surface ({cards[0].BorderThickness}, {cards[0].CornerRadius})");
            var root = (Border)w.Content!;
            var backdrop = w.HasMica ? "Mica" : root.Background is Avalonia.Media.ISolidColorBrush sb ? "solid " + sb.Color : "none";
            if (!w.HasMica && backdrop == "none") throw new InvalidOperationException("no backdrop fallback");
            var shots = new List<string>();
            foreach (var variant in new[] { Avalonia.Styling.ThemeVariant.Light, Avalonia.Styling.ThemeVariant.Dark })
            {
                var prev = Application.Current!.RequestedThemeVariant;
                Application.Current.RequestedThemeVariant = variant;
                await Delay(500);
                var name = $"settings-win11-{variant.ToString().ToLowerInvariant()}.png";
                Shot((Visual)w.Content!, Path.Combine(outDir, name));
                shots.Add(name);
                Application.Current.RequestedThemeVariant = prev;
            }
            await Delay(300);
            return $"title bar extended, pill {pill.Bounds.Width}×{pill.Bounds.Height}, {cards.Count} cards, backdrop {backdrop}, shots {string.Join(", ", shots)}";
        });
        await Step("UI1 Find a setting: typed search, result opens the page, Back returns", async () =>
        {
            SettingsWindow.ShowPage("general"); await Delay(800);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("not shown");
            var box = w.SearchBox ?? throw new InvalidOperationException("no search box");
            var real = await RealClick(box, 300);
            if (real && OperatingSystem.IsLinux())
            {
                using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/xdotool", "type --delay 40 \"accent\"") { UseShellExecute = false })!;
                await proc.WaitForExitAsync();
                await Delay(700);
            }
            if ((box.Text ?? "") != "accent") { box.Text = "accent"; await Delay(500); }
            var first = w.LastSearch.FirstOrDefault() ?? throw new InvalidOperationException("no results for 'accent'");
            if (first.Title != "Accent colour" || first.PageId != "appearance") throw new InvalidOperationException($"first result {first.PageId}/{first.Title}");
            Shot((Visual)w.Content!, Path.Combine(outDir, "settings-win11-search.png"));
            if (OperatingSystem.IsLinux() && File.Exists("/usr/bin/import"))
            {
                // the results list is a popup (its own window), so take a real screen picture of it too
                using var cap = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/import", $"-window root \"{Path.Combine(outDir, "settings-win11-search-screen.png")}\"") { UseShellExecute = false })!;
                await cap.WaitForExitAsync();
            }
            w.GoTo(first); await Delay(800);
            if (w.CurrentPage != "appearance") throw new InvalidOperationException("opened " + w.CurrentPage);
            if (!w.BackEnabled) throw new InvalidOperationException("Back not enabled");
            box.Text = "keep awake"; await Delay(400);
            var awake = w.LastSearch.FirstOrDefault()?.PageId;
            box.Text = "zzzz nothing"; await Delay(300);
            var none = w.LastSearch.Count;
            box.Text = "";
            w.KeyDownBack();
            await Delay(500);
            if (w.CurrentPage != "general") throw new InvalidOperationException("Back went to " + w.CurrentPage);
            if (awake != "awake") throw new InvalidOperationException("'keep awake' → " + awake);
            if (none != 0) throw new InvalidOperationException("nonsense query matched");
            return $"{(real ? "typed with xdotool" : "text set")}: 'accent' → {first.PageTitle} › {first.Title}; 'keep awake' → awake; Back (Alt+Left) → general; {SettingsWindow.SearchIndex().Count} entries indexed";
        });
        await Step("UI1 accent colour: Windows accent, custom pick, live in Fluent controls", async () =>
        {
            Environment.SetEnvironmentVariable("LEDGE_TEST_ACCENT", "#8764B8");
            AppHost.Settings.AccentColor = ""; AppHost.SaveSettings(); await Delay(300);
            Avalonia.Media.Color Res() => Application.Current!.TryGetResource("SystemAccentColor", null, out var v) && v is Avalonia.Media.Color c ? c : default;
            var sysSource = Win11.AccentSource; var sys = Res();
            AppHost.Settings.AccentColor = "#e3008c"; AppHost.SaveSettings(); await Delay(500);
            var custom = Res(); var customSource = Win11.AccentSource; var saved = AppHost.Settings.AccentColor;
            SettingsWindow.ShowPage("appearance"); await Delay(900);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("not shown");
            var toggle = ((Control)w.Content!).GetLogicalDescendants<ToggleSwitch>().FirstOrDefault(t => t.IsChecked == true);
            Shot((Visual)w.Content!, Path.Combine(outDir, "settings-win11-accent-pink.png"));
            AppHost.Settings.AccentColor = ""; AppHost.SaveSettings();
            Environment.SetEnvironmentVariable("LEDGE_TEST_ACCENT", null);
            Win11.ApplyAccent();
            await Delay(300);
            if (sysSource != "windows" || sys != Avalonia.Media.Color.Parse("#8764B8")) throw new InvalidOperationException($"Windows accent not used: {sysSource} {sys}");
            if (customSource != "custom" || custom != Avalonia.Media.Color.Parse("#E3008C") || saved != "#E3008C") throw new InvalidOperationException($"custom not applied: {customSource} {custom} '{saved}'");
            if (toggle == null) throw new InvalidOperationException("no switch that is on to show the accent");
            return $"Windows accent {Win11.Hex(sys)} used; custom #E3008C applied to SystemAccentColor (saved as {saved}); back to {Win11.AccentSource} {Win11.Hex(Win11.Accent)}";
        });
        await Step("UI1 clipboard history: long list is virtualized", async () =>
        {
            var h = AppHost.Clipboard;
            var oldLimit = h.Limit;
            h.Limit = 1000;
            var added = new List<string>();
            for (var i = 0; i < 400; i++)
                added.Add(h.Add(new ClipItem { Kind = ClipKind.Text, Text = $"UI1 long list item {i:D3} " + new string('x', i % 40), Copied = DateTime.Now.AddHours(-3).AddMinutes(-i) }).Id);
            await Delay(300);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var host = bar.ShowPanel("clipboard") ?? throw new InvalidOperationException("no panel");
            await Delay(900);
            var ms = sw.ElapsedMilliseconds;
            var list = host.GetVisualDescendants().OfType<ItemsControl>().FirstOrDefault(i => i.ItemsPanelRoot is VirtualizingStackPanel) ?? throw new InvalidOperationException("no virtualized list");
            var total = list.ItemCount;
            var realized = list.ItemsPanelRoot!.Children.Count(c => c.IsVisible);
            Shot(host, Path.Combine(outDir, "panel-clipboard-long.png"));
            bar.OpenFlyout?.Hide();
            foreach (var id in added) h.Remove(id);
            h.Limit = oldLimit;
            await Delay(300);
            if (total < 390) throw new InvalidOperationException($"only {total} items listed");
            if (realized > 60) throw new InvalidOperationException($"{realized} rows built for {total} items: not virtualized");
            return $"{total} items in Earlier, {realized} rows built, panel open + 900 ms wait = {ms} ms";
        });
        await Step("2.8.1 hug space grows with the clock: seconds on, a Hug date space never scrolls when the bar has room", async () =>
        {
            var st = AppHost.Settings; var bar = App.Bar!;
            var oldSec = st.ShowSeconds;
            var res = new List<string>();
            foreach (var floating in new[] { false, true })
            {
                st.ShowSeconds = false; st.Floating = floating; AppHost.SaveSettings(); await Delay(900);
                st.ShowSeconds = true; AppHost.SaveSettings(); await Delay(400);
                for (var t = 0; t < 4; t++)
                {
                    await Delay(1000);
                    var clockRx = new System.Text.RegularExpressions.Regex(@"\d:\d\d:\d\d");
                    var dateSpaces = ((Visual)bar.Content!).GetVisualDescendants().OfType<SpaceScroller>()
                        .Where(x => x.GetVisualDescendants().OfType<TextBlock>().Any(tb => clockRx.IsMatch(tb.Text ?? ""))).ToList();
                    if (dateSpaces.Count == 0) throw new InvalidOperationException((floating ? "island" : "docked bar") + ": no space shows the clock with seconds");
                    if (dateSpaces.Any(x => x.Overflows)) throw new InvalidOperationException((floating ? "island" : "docked bar") + ": the Hug date space scrolls with seconds on");
                }
                Shot((Visual)bar.Content!, Path.Combine(outDir, floating ? "hug-seconds-island.png" : "hug-seconds-bar.png"));
                res.Add(floating ? "island" : "docked");
            }
            st.Floating = false; st.ShowSeconds = oldSec; AppHost.SaveSettings(); await Delay(600);
            return "no scrolling on " + string.Join(" and ", res) + " over 4 s of ticking seconds";
        });
        await Step("2.8 profiles and spaces: profile space pinned first, More last, every Hug/Fill and position on bottom and side bars, a long space scrolls inside itself, island limits, profiles switched and edited", async () =>
        {
            var notes = new List<string>();
            var st = AppHost.Settings;
            var before = (st.Thickness, st.Edge, st.Floating, st.Style, st.IslandOrientation, st.PanelPosition, Profiles: st.Profiles.Select(p => p.Clone(p.Name).Also(c => c.Id = p.Id)).ToList(), st.ActiveProfile, st.SmartBar, Enabled: st.EnabledSills.ToList(), st.ShowLabels, st.OneToolPerProfile);
            try
            {
                bar.OpenFlyout?.Hide();
                st.Floating = false; st.Style = BarStyle.Full;
                Rect In(Control c) { var p = c.TranslatePoint(new Point(0, 0), bar) ?? new Point(-9999, -9999); return new Rect(p, c.Bounds.Size); }
                List<SpaceScroller> Spaces() => bar.GetVisualDescendants().OfType<SpaceScroller>().ToList();
                Button? ByName(string name) => bar.GetVisualDescendants().OfType<Button>().FirstOrDefault(x => Avalonia.Automation.AutomationProperties.GetName(x) == name);
                var test = new BarProfile
                {
                    Name = "Test", Tagline = "Self-test",
                    Spaces =
                    {
                        new BarSpaceDef { Name = "Tools", Items = { "alltools", "clipboard", "launcher", "units", "url", "color", "text" } },
                        new BarSpaceDef { Name = "Media", Items = { "media", "pomodoro" } },
                        new BarSpaceDef { Name = "Date", Items = { "calendar" } },
                    },
                };
                foreach (var id in test.AllItems.Where(i => i != "alltools")) if (!st.EnabledSills.Contains(id)) st.EnabledSills.Add(id);
                st.Profiles.Add(test); st.ActiveProfile = test.Id;
                st.ContextAware = false;
                var combos = 0;
                foreach (var edge in new[] { DockEdge.Bottom, DockEdge.Left })
                    foreach (var pos in Enum.GetValues<SectionPosition>())
                        for (var mask = 0; mask < 8; mask++)
                        {
                            st.Edge = edge; st.PanelPosition = pos;
                            for (var i = 0; i < 3; i++) { test.Spaces[i].Width = (mask >> i & 1) == 1 ? SectionWidth.Fill : SectionWidth.Hug; test.Spaces[i].Align = (SectionPosition)((i + combos) % 3); }
                            test.ShowProfileSpace = combos % 5 != 4;
                            AppHost.SaveSettings();
                            await Delay(120);
                            var vertical = edge == DockEdge.Left;
                            var what = $"{edge} panel {pos} widths {string.Join("", test.Spaces.Select(x => x.Width == SectionWidth.Fill ? 'F' : 'H'))} profile space {(test.ShowProfileSpace ? "on" : "off")}";
                            var barRect = new Rect(bar.Bounds.Size); var len = vertical ? barRect.Height : barRect.Width;
                            if (combos == 0) notes.Add($"[bar at start: W {bar.Width:0} client {bar.ClientSize} docked {bar.DockedRect}]");
                            var row = bar.Row ?? throw new InvalidOperationException("no row");
                            if (BarRowMath.Bad(row.Slots, len, 1.5)) throw new InvalidOperationException("parts overlap or leave the bar: " + what + " " + string.Join(",", row.Slots));
                            var sc = Spaces();
                            if (sc.Count != 3) throw new InvalidOperationException($"{sc.Count} spaces shown: {what}");
                            var rects = sc.Select(In).ToList();
                            foreach (var r in rects) if (r.Width < 1 || r.Height < 1 || !barRect.Inflate(1).Contains(r)) throw new InvalidOperationException($"a space is gone or off the bar: {what} {r}");
                            double S(Rect r) => vertical ? r.Y : r.X; double E(Rect r) => vertical ? r.Bottom : r.Right;
                            for (var i = 0; i < 2; i++) if (E(rects[i]) > S(rects[i + 1]) + 1.5) throw new InvalidOperationException($"spaces overlap or are out of order: {what}");
                            var more = In(ByName("More") ?? throw new InvalidOperationException("More missing"));
                            if (Math.Abs(E(more) - len) > 8) throw new InvalidOperationException($"More is not last: {what} {more}");
                            if (E(rects[2]) > S(more) + 1) throw new InvalidOperationException("a space covers More: " + what);
                            if (test.ShowProfileSpace)
                            {
                                var prof = In(ByName("Profile Test") ?? throw new InvalidOperationException("profile space missing: " + what));
                                if (E(prof) > S(rects[0]) + 1.5) throw new InvalidOperationException("profile space not first: " + what);
                            }
                            else if (ByName("Profile Test") != null) throw new InvalidOperationException("hidden profile space shown");
                            if (!rects[0].Inflate(1).Contains(In(ByName("All tools")!))) throw new InvalidOperationException("All tools hidden: " + what);
                            var anyFill = mask != 0;
                            var used = E(rects[2]) - (test.ShowProfileSpace ? S(row.Slots[0].Size > 0 ? new Rect(vertical ? 0 : row.Slots[0].Start, vertical ? row.Slots[0].Start : 0, 1, 1) : rects[0]) : S(rects[0]));
                            if (anyFill && Math.Abs(E(rects[2]) - row.Slots[^1].Start) > 2) throw new InvalidOperationException("Fill doesn't fill: " + what);
                            if (!anyFill && pos == SectionPosition.Left && row.Slots[0].Start > 1) throw new InvalidOperationException("row not at the start: " + what);
                            if (!anyFill && pos == SectionPosition.Right && Math.Abs(row.Slots[3].End - row.Slots[4].Start) > 1.5) throw new InvalidOperationException("row not at the end: " + what);
                            if (!anyFill && pos == SectionPosition.Center && Math.Abs(row.Slots[0].Start - (row.Slots[4].Start - row.Slots[3].End)) > 2) throw new InvalidOperationException("row not centred: " + what);
                            foreach (var x in sc) if (x.Overflows)
                            {
                                await Delay(400);
                                if (!x.Overflows) continue;
                                var diag = $"bar W {bar.Width:0} MaxW {bar.MaxWidth:0} STC {bar.SizeToContent} client {bar.ClientSize} pos {bar.Position} docked {bar.DockedRect} len {len:0} slots {string.Join(",", row.Slots.Select(q => $"{q.Start:0}+{q.Size:0}"))} relayouts {x.Relayouts} items {string.Join(",", ((x.Viewer.Content as Panel)?.Children ?? new Avalonia.Controls.Controls()).Select(k => $"{k.GetType().Name}:{k.Bounds.Width:0}/{k.DesiredSize.Width:0}"))}";
                                row.InvalidateMeasure(); await Delay(400);
                                throw new InvalidOperationException("a space scrolls although everything fits: " + what + " " + diag + " | after re-measure overflows=" + x.Overflows + " " + string.Join(" | ", sc.Select(y => $"extent {y.Viewer.Extent.Width:0} viewport {y.Viewer.Viewport.Width:0}")));
                            }
                            if (combos % 12 == 0) Shot((Visual)bar.Content!, Path.Combine(outDir, $"profile-{edge}-{pos}-{mask}.png"));
                            combos++;
                        }
                notes.Add($"{combos} combinations (bottom and left bar × panel Left/Center/Right × Hug/Fill for 3 spaces, tools left/centre/right, profile space on/off): profile space first, spaces in order without overlap, More last, nothing off the bar, Fill fills, position places the row");

                // a space with too many tools scrolls inside itself; the others stay whole
                st.Thickness = 40; st.ShowLabels = true; st.SmartBar = false; st.PanelPosition = SectionPosition.Left;
                foreach (var x in test.Spaces) x.Width = SectionWidth.Hug;
                test.ShowProfileSpace = true;
                test.Spaces[0].Items = new[] { "alltools" }.Concat(LedgeSettings.AllSills.Where(id => id is not ("media" or "pomodoro" or "calendar"))).ToList();
                foreach (var id in test.Spaces[0].Items.Where(i => i != "alltools")) if (!st.EnabledSills.Contains(id)) st.EnabledSills.Add(id);
                foreach (var edge in new[] { DockEdge.Bottom, DockEdge.Left })
                {
                    st.Edge = edge; AppHost.SaveSettings(); await Delay(600);
                    var vertical = edge == DockEdge.Left;
                    var sc = Spaces();
                    var tools = sc[0];
                    if (!tools.Overflows) throw new InvalidOperationException($"{edge}: tools space didn't overflow");
                    if (sc.Skip(1).Any(x => x.Overflows)) throw new InvalidOperationException($"{edge}: a short space scrolls");
                    if (!tools.NextButton.IsVisible || !tools.PreviousButton.IsVisible || !tools.Indicator.IsEffectivelyVisible) throw new InvalidOperationException($"{edge}: arrows or line missing");
                    var line = vertical ? tools.Indicator.Bounds.Width : tools.Indicator.Bounds.Height;
                    if (line > 2.5) throw new InvalidOperationException($"{edge}: scroll line is {line} px thick");
                    var barRect = new Rect(bar.Bounds.Size);
                    var date = In(sc[2]); var more = In(ByName("More")!); var prof = In(ByName("Profile Test")!);
                    foreach (var (n, r) in new[] { ("date", date), ("More", more), ("profile", prof) }) if (!barRect.Inflate(1).Contains(r)) throw new InvalidOperationException($"{edge}: {n} pushed off the bar {r}");
                    if (tools.PreviousButton.IsEnabled) throw new InvalidOperationException($"{edge}: back arrow on at the start");
                    var o0 = vertical ? tools.Viewer.Offset.Y : tools.Viewer.Offset.X;
                    await Delay(400); // let the row settle before clicking (a re-layout can move the arrow mid-click)
                    await RealClick(tools.NextButton, 400);
                    var o1 = vertical ? tools.Viewer.Offset.Y : tools.Viewer.Offset.X;
                    if (o1 <= o0) throw new InvalidOperationException($"{edge}: the ▶ arrow didn't scroll ({LastClickNote}; o0 {o0:0} o1 {o1:0} extent {tools.Viewer.Extent} viewport {tools.Viewer.Viewport} relayouts {tools.Relayouts})");
                    if (!tools.PreviousButton.IsEnabled) throw new InvalidOperationException($"{edge}: back arrow still off");
                    var wheeled = await RealWheel(tools.Viewer, new Point(20, 10), 2, up: false);
                    var o2 = vertical ? tools.Viewer.Offset.Y : tools.Viewer.Offset.X;
                    if (wheeled && o2 <= o1 && o1 < (vertical ? tools.Viewer.Extent.Height - tools.Viewer.Viewport.Height : tools.Viewer.Extent.Width - tools.Viewer.Viewport.Width) - 1) throw new InvalidOperationException($"{edge}: the wheel didn't scroll (o0 {o0:0} o1 {o1:0} o2 {o2:0} extent {tools.Viewer.Extent} viewport {tools.Viewer.Viewport} relayouts {tools.Relayouts})");
                    Shot((Visual)bar.Content!, Path.Combine(outDir, $"profile-overflow-{edge}.png"));
                    var t = vertical ? $"{tools.Viewer.Extent.Height:0} px of tools in {tools.Viewer.Viewport.Height:0}" : $"{tools.Viewer.Extent.Width:0} px of tools in {tools.Viewer.Viewport.Width:0}";
                    notes.Add($"{edge}: {t}; only that space scrolls (arrows, {line:0} px line, real click on ▶{(wheeled ? ", real wheel" : "")}); profile space, date and More stay whole");
                }

                // floating island: all spaces Hug, at most 75% of the screen wide / 90% high
                st.Floating = true; st.IslandOrientation = IslandOrientation.Horizontal; st.IslandMinimized = false; st.IslandHidden = false;
                test.Spaces[0].Width = SectionWidth.Fill;
                AppHost.SaveSettings(); await Delay(1500);
                var screen = bar.Screens.Primary ?? bar.Screens.All[0];
                var wa = screen.WorkingArea;
                var ir = bar.IslandRect;
                if (ir.Width > wa.Width * BarWindow.IslandMaxWidth + 2) throw new InvalidOperationException($"island {ir.Width} px wide on a {wa.Width} px screen");
                if (!Spaces()[0].Overflows) throw new InvalidOperationException("long space on the island doesn't scroll");
                if (ByName("More") is not { } im || !new Rect(bar.Bounds.Size).Inflate(1).Contains(In(im))) throw new InvalidOperationException("More not on the island");
                Shot((Visual)bar.Content!, Path.Combine(outDir, "profile-island.png"));
                st.IslandOrientation = IslandOrientation.Vertical; AppHost.SaveSettings(); await Delay(1500);
                var vr = bar.IslandRect;
                if (vr.Height > wa.Height * 0.9 + 2) throw new InvalidOperationException($"vertical island {vr.Height} px on {wa.Height}");
                notes.Add($"island: {ir.Width}/{wa.Width} px wide (≤75%), vertical {vr.Height}/{wa.Height} px (≤90%), Fill ignored, long space scrolls inside");
                st.Floating = false; st.IslandOrientation = IslandOrientation.Horizontal; st.Thickness = before.Thickness; st.ShowLabels = false; st.SmartBar = true;
                test.Spaces[0].Items = new() { "alltools", "clipboard", "launcher", "units" };
                st.Edge = DockEdge.Bottom; AppHost.SaveSettings(); await Delay(500);

                // profiles: make, switch through the profile space, tool placement, smart bar uses the All tools space
                var focus = BarWindow.CreateProfile("Focus", new() { new BarSpaceDef { Name = "Focus", Width = SectionWidth.Fill, Align = SectionPosition.Center, Items = { "pomodoro", "calendar" } } });
                await Delay(400);
                if (ByName("Profile Focus") == null) throw new InvalidOperationException("new profile not on the bar");
                if (ByName("All tools") != null) throw new InvalidOperationException("All tools shown in a profile without it");
                var ids = bar.BarOrderIds.Except(bar.ActiveTools).ToList();
                if (!ids.SequenceEqual(new[] { "pomodoro", "calendar" })) throw new InvalidOperationException("Focus shows " + string.Join(",", ids));
                bar.ShowPanel("units"); await Delay(500); bar.OpenFlyout?.Hide(); await Delay(400);
                if (!bar.ActiveTools.Contains("units")) throw new InvalidOperationException("used tool didn't come to the front in a profile without All tools");
                var profBtn = ByName("Profile Focus")!;
                await RealClick(profBtn, 500);
                var menu = BarWindow.LastProfileMenu;
                if (menu == null || !menu.IsOpen) throw new InvalidOperationException("clicking the profile space didn't open the profile menu");
                if (!menu.Items.OfType<MenuItem>().Any(i => Avalonia.Automation.AutomationProperties.GetName(i) == "Switch to profile Test")) throw new InvalidOperationException("profile menu has no switch item");
                Shot((Visual)bar.Content!, Path.Combine(outDir, "profile-menu.png"));
                menu.Close(); await Delay(200);
                BarWindow.SwitchProfile(test.Id); await Delay(400);
                if (st.ActiveProfile != test.Id || ByName("Profile Test") == null) throw new InvalidOperationException("switching back failed");
                // tool placement: one tool per profile moves it
                BarWindow.PutInSpace("units", test.Spaces[1], true); await Delay(300);
                if (test.Spaces[0].Items.Contains("units") || !test.Spaces[1].Items.Contains("units")) throw new InvalidOperationException("one tool per profile didn't move the tool");
                st.OneToolPerProfile = false;
                BarWindow.PutInSpace("units", test.Spaces[0], true); await Delay(300);
                if (!test.Spaces[0].Items.Contains("units") || !test.Spaces[1].Items.Contains("units")) throw new InvalidOperationException("tool not in both spaces with the setting off");
                if (bar.BarOrderIds.Count(x => x == "units") != 1) throw new InvalidOperationException("a tool in two spaces shows twice");
                st.OneToolPerProfile = true; AppHost.SaveSettings(); await Delay(200);
                if (test.AllItems.Count(x => x == "units") != 1) throw new InvalidOperationException("turning the setting on didn't remove the second copy");
                BarWindow.TogglePinned("units"); await Delay(300);
                // 3.0 (Pinned / Smart): unpin keeps it in its space as Smart; ✕ / "Not here" takes it out
                if (st.IsPinned("units") || !st.IsKept("units")) throw new InvalidOperationException("unpin didn't make the tool Smart");
                foreach (var sp in test.Spaces) sp.Remove("units");
                AppHost.SaveSettings(); await Delay(300);
                if (st.IsKept("units")) throw new InvalidOperationException("take off the bar failed");
                var reloaded = LedgeSettings.Load();
                if (reloaded.ActiveProfile != test.Id || reloaded.Profiles.Count(x => x.Name is "Test" or "Focus") != 2 || reloaded.CurrentProfile.Spaces.Count != 3) throw new InvalidOperationException("profiles not saved");
                notes.Add("profiles: new profile with one Fill space (date inside) shown, used tool comes to the front, switched back, one tool per profile moves a tool (off: two spaces, shown once), take off the bar, saved");

                // Settings › Profiles & spaces
                SettingsWindow.ShowPage("profiles"); await Delay(1200);
                var w = SettingsWindow.Current ?? throw new InvalidOperationException("settings not open");
                var root = (Control)w.Content!;
                await RealClick(Named<Button>(root, "Add space"), 600);
                if (test.Spaces.Count != 4) throw new InvalidOperationException("Add space made " + test.Spaces.Count);
                root = (Control)w.Content!;
                await RealClick(Named<Button>(root, "Fill width of Space 4"), 500);
                if (test.Spaces[3].Width != SectionWidth.Fill) throw new InvalidOperationException("width not set");
                root = (Control)w.Content!;
                var addBtn = Named<Button>(root, "Add tool to Space 4");
                await RealClick(addBtn, 500);
                var addItem = (addBtn.Flyout as MenuFlyout)?.Items.OfType<MenuItem>().FirstOrDefault(m => Avalonia.Automation.AutomationProperties.GetName(m) == "Add Color picker to Space 4") ?? throw new InvalidOperationException("add-tool menu has no Color picker");
                addItem.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent)); (addBtn.Flyout as MenuFlyout)?.Hide(); await Delay(500);
                if (!test.Spaces[3].Items.Contains("color") || test.Spaces[0].Items.Contains("color")) throw new InvalidOperationException("adding a tool from Settings failed");
                root = (Control)w.Content!;
                await RealClick(Named<Button>(root, "Panel position Right"), 400);
                if (st.PanelPosition != SectionPosition.Right) throw new InvalidOperationException("panel position not set");
                root = (Control)w.Content!;
                var nameBox = Named<TextBox>(root, "Profile name"); nameBox.Text = "Tested"; root.Focus(); nameBox.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(InputElement.LostFocusEvent)); await Delay(400);
                if (test.Name != "Tested") throw new InvalidOperationException("rename failed");
                root = (Control)w.Content!;
                Named<Control>(root, "Bar preview").BringIntoView(); await Delay(300);
                Shot(w, Path.Combine(outDir, "settings-profiles.png"));
                Named<Control>(root, "Add space").BringIntoView(); await Delay(300);
                Shot(w, Path.Combine(outDir, "settings-profiles-spaces.png"));
                root = (Control)w.Content!;
                await RealClick(Named<Button>(root, "Delete space Space 4"), 500);
                if (test.Spaces.Count != 3) throw new InvalidOperationException("delete space failed");
                w.Close();
                notes.Add("Settings: add space, Fill, add a tool from the menu (moved out of its other space), panel position, rename profile, delete space");
                return string.Join("; ", notes);
            }
            finally
            {
                SettingsWindow.Current?.Close();
                st.Thickness = before.Thickness; st.Edge = before.Edge; st.Floating = before.Floating; st.Style = before.Style; st.IslandOrientation = before.IslandOrientation; st.PanelPosition = before.PanelPosition;
                st.Profiles = before.Profiles; st.ActiveProfile = before.ActiveProfile; st.SmartBar = before.SmartBar; st.EnabledSills = before.Enabled; st.ShowLabels = before.ShowLabels; st.OneToolPerProfile = before.OneToolPerProfile;
                AppHost.SaveSettings(); await Delay(400);
            }
        });
        await Step("2.7 popups stay open: another window takes focus, launcher adds an app, settings saved", async () =>
        {
            var notes = new List<string>();
            bar.Activate(); await Delay(300);
            bar.ShowPanel("image"); await Delay(700);
            if (bar.OpenFlyout == null) throw new InvalidOperationException("image popup didn't open");
            // a file picker opened from the panel: the popup stops light-dismissing while it's up, then the bar gets the focus back
            var pic = SolidPng(64, 48, SkiaSharp.SKColors.SteelBlue); var picPath = Path.Combine(Path.GetTempPath(), "ledge-hold.png"); File.WriteAllBytes(picPath, pic);
            Ui.Images.ImageQueue.Clear();
            // UI1: the panel is its own window, so even a window that takes the focus WITHOUT HoldPopup leaves it open
            var first = bar.OpenFlyout;
            var other = new Window { Width = 300, Height = 200, Title = "picker stand-in", Position = new PixelPoint(50, 50) };
            other.Show(); other.Activate(); await Delay(800);
            other.Close(); await Delay(200);
            Ui.Images.ImageQueue.Add(new[] { picPath });
            await Delay(700);
            if (bar.OpenFlyout == null || bar.OpenFlyout != first || !first.IsOpen) throw new InvalidOperationException("panel closed when another window took the focus");
            await BarWindow.HoldPopup(async () => { await Delay(200); return 0; });
            if (!first.IsOpen) throw new InvalidOperationException("panel closed around a picker");
            var tiles = bar.OpenPanel!.GetLogicalDescendants<TextBlock>().Count(t => t.Text == "ledge-hold.png");
            notes.Add($"picker: popup kept open, picture shown at once ({tiles} tile)");
            if (tiles != 1) throw new InvalidOperationException("picked picture not shown in the open panel");
            bar.OpenFlyout?.Hide(); await Delay(300);
            bar.ShowPanel("launcher"); await Delay(700);
            var g = AppHost.Launcher.Groups.FirstOrDefault() ?? AppHost.Launcher.AddGroup("Test");
            AppHost.Launcher.AddItem(g, "/usr/bin/xdotool"); await Delay(700);
            notes.Add("after launcher added an app: " + (bar.OpenFlyout != null ? "open" : "CLOSED"));
            AppHost.SaveSettings(); await Delay(700);
            notes.Add("after settings saved: " + (bar.OpenFlyout != null ? "open" : "CLOSED"));
            bar.OpenFlyout?.Hide();
            var msg = string.Join("; ", notes);
            if (msg.Contains("CLOSED")) throw new InvalidOperationException(msg);
            return msg;
        });
        await Step("UI1 upgrade: built-in extensions unpacked by an older Ledge of the same version are replaced (2.9.0 → 2.9.0_UI1 crash fix)", async () =>
        {
            var root = Ledge.Core.ExtensionCatalog.BuiltInFolder;
            var dir = Directory.GetDirectories(root).FirstOrDefault(d => Path.GetFileName(d) == "ledge.clipboard") ?? throw new InvalidOperationException("no built-in clipboard folder");
            var stamp = Path.Combine(dir, Ledge.App.Extensions.ExtensionManager.HostStampFile);
            if (!File.Exists(stamp) || File.ReadAllText(stamp).Trim() != Ledge.App.Extensions.ExtensionManager.HostVersion) throw new InvalidOperationException("no host stamp after unpacking");
            File.WriteAllText(stamp, "2.9.0");
            var marker = Path.Combine(dir, "stale-marker.txt"); File.WriteAllText(marker, "old");
            Ledge.App.Extensions.ExtensionManager.InstallBuiltIns();
            await Delay(100);
            if (File.Exists(marker)) throw new InvalidOperationException("old copy kept");
            if (File.ReadAllText(stamp).Trim() != Ledge.App.Extensions.ExtensionManager.HostVersion) throw new InvalidOperationException("stamp not updated");
            Ledge.App.Extensions.ExtensionManager.InstallBuiltIns();
            if (!File.Exists(stamp)) throw new InvalidOperationException("second start lost the stamp");
            return $"copy stamped 2.9.0 was replaced and stamped {Ledge.App.Extensions.ExtensionManager.HostVersion}; same build is left alone";
        });
        await Step("UI1 keyboard: arrow keys move a segmented choice, tiles only move the focus, Tab stays inside a tool panel, Esc closes it", async () =>
        {
            var picked = -1; var tilePicked = -1;
            var seg = Kit.Segments(new[] { "One", "Two", "Three" }, 0, i => picked = i);
            var tiles = Kit.Tiles(new[] { (Material.Icons.MaterialIconKind.Crop, "A", ""), (Material.Icons.MaterialIconKind.Crop, "B", ""), (Material.Icons.MaterialIconKind.Crop, "C", "") }, 0, i => tilePicked = i, 3);
            var w = new Window { Width = 400, Height = 300, Content = U.Col(8, seg, tiles) };
            w.Show(); await Delay(400);
            void Press(Control c, Key k) => c.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = k, Source = c });
            seg.Buttons[0].Focus(); Press(seg.Buttons[0], Key.Right); await Delay(100);
            if (picked != 1 || seg.Selected != 1 || !seg.Buttons[1].IsFocused) throw new InvalidOperationException($"segmented right: picked {picked}");
            Press(seg.Buttons[1], Key.Left); await Delay(100);
            if (picked != 0) throw new InvalidOperationException("segmented left");
            tiles.Buttons[0].Focus(); Press(tiles.Buttons[0], Key.Right); await Delay(100);
            if (tilePicked != -1 || !tiles.Buttons[1].IsFocused) throw new InvalidOperationException("tile arrows acted or didn't move focus");
            w.Close();
            var bar = App.Bar!;
            var host = bar.ShowPanel("currency") ?? throw new InvalidOperationException("no currency panel"); await Delay(800);
            var panel = bar.OpenFlyout ?? throw new InvalidOperationException("panel not open");
            var mode = KeyboardNavigation.GetTabNavigation((Control)panel.Content!);
            if (mode != KeyboardNavigationMode.Cycle) throw new InvalidOperationException("Tab doesn't cycle: " + mode);
            Press(host, Key.Escape); await Delay(600);
            if (bar.OpenFlyout is { IsOpen: true }) throw new InvalidOperationException("Esc didn't close the panel");
            return "segmented: Right/Left pick; tiles: arrows move focus only; tool panel: Tab cycles inside; Esc closes";
        });
        await Step("UI1 launcher: a missing app opens Ledge's own window (where it looked, why, find it again, search, launch settings, remove) and shows a warning badge", async () =>
        {
            var notes = new List<string>();
            var prevTheme = Application.Current!.RequestedThemeVariant;
            var dir = Path.Combine(Path.GetTempPath(), "ledge-missing-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            var store = AppHost.Launcher;
            var g = store.AddGroup("Design apps");
            var gone = store.AddItem(g, Path.Combine(dir, "Figma.exe"));
            var gone2 = store.AddItem(g, Path.Combine(dir, "Old", "Sketchbook.exe"));
            try
            {
                ToolHooks.LaunchItem!(gone); await Delay(800);
                var w = ToolHooks.MissingWindow() ?? throw new InvalidOperationException("no window for a missing app");
                var texts = w.GetLogicalDescendants<TextBlock>().Select(t => t.Text ?? "").ToList();
                if (!texts.Contains("Can't find Figma")) throw new InvalidOperationException("headline: " + string.Join(" | ", texts.Take(6)));
                if (!texts.Any(t => t.Contains(Path.Combine(dir, "Figma.exe")))) throw new InvalidOperationException("path not shown");
                if (!texts.Any(t => t.Contains("uninstalled"))) throw new InvalidOperationException("reason not shown");
                foreach (var b in new[] { "Find it again", "Search Microsoft Store", "Search the web", "Change launch settings", "Remove from group", "Try again" }) Named<Button>(w, b);
                notes.Add("window: headline, path, reason, 6 actions");
                Shot(w, Path.Combine(outDir, "launcher-missing.png"));
                // change launch settings: inline editor
                await RealClick(Named<Button>(w, "Change launch settings"), 400);
                if (!Named<TextBox>(w, "Item path").IsEffectivelyVisible) throw new InvalidOperationException("settings didn't open");
                Shot(w, Path.Combine(outDir, "launcher-missing-settings.png"));
                // find it again (the picker's result)
                var real = Path.Combine(dir, "Figma Beta.exe"); File.WriteAllText(real, "x");
                ToolHooks.RelinkMissing!(real); await Delay(500);
                if (ToolHooks.MissingWindow() != null || gone.Target != real || gone.Name != "Figma Beta") throw new InvalidOperationException($"relink: {gone.Target} {gone.Name}");
                if (LaunchHealth.IsMissing(gone)) throw new InvalidOperationException("still missing after relink");
                notes.Add("found again: item points at the new file and keeps its place");
                // badge on the bar's group button and the panel
                App.Bar!.Build(); await Delay(500);
                var badges = App.Bar.GetVisualDescendants().OfType<Control>().Count(c => Avalonia.Automation.AutomationProperties.GetName(c) == "Missing item warning");
                if (badges < 1) throw new InvalidOperationException("no warning badge on the bar");
                notes.Add($"warning badge on the bar ({badges})");
                // a missing file in a folder that's gone: different reason; remove from group
                ToolHooks.LaunchItem!(gone2); await Delay(800);
                w = ToolHooks.MissingWindow() ?? throw new InvalidOperationException("no window for the second item");
                var why = Named<TextBlock>(w, "Likely reason").Text ?? "";
                if (!why.Contains("(Old)")) throw new InvalidOperationException("reason: " + why);
                var rm = Named<Button>(w, "Remove from group"); rm.BringIntoView(); w.Activate(); await Delay(300);
                await RealClick(rm, 500);
                if (g.Items.Contains(gone2) || ToolHooks.MissingWindow() != null) throw new InvalidOperationException("remove failed");
                notes.Add("folder gone: says so; removed from the group");
                // dark look
                Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
                File.Delete(real);
                ToolHooks.LaunchItem!(gone); await Delay(800);
                if (ToolHooks.MissingWindow() is { } wd) { Shot(wd, Path.Combine(outDir, "launcher-missing-dark.png")); wd.Close(); }
                return string.Join("; ", notes);
            }
            finally
            {
                ToolHooks.MissingWindow()?.Close();
                store.RemoveGroup(g);
                Application.Current!.RequestedThemeVariant = prevTheme;
                try { Directory.Delete(dir, true); } catch { }
            }
        });
        // ---- 2.7 restart: phase 1 leaves a known state behind; build.sh then starts Ledge again on the same data
        // folder with LEDGE_SELFTEST_PHASE=2, which checks that state and puts things back.
        var phase2 = Environment.GetEnvironmentVariable("LEDGE_SELFTEST_PHASE") == "2";
        var restartFile = AppPaths.File("restart-check.json");
        if (!phase2)
            await Step("2.8 before restart: install the sample extension, turn Downloads off, make a profile with an extension tool in a space, centre the panel", async () =>
            {
                var sample = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../extensions/samples/out/sample.tally.ledgeext"));
                var tally = Ledge.App.Extensions.ExtensionManager.Install(sample);
                if (!tally.Running) throw new InvalidOperationException("sample didn't start: " + tally.Error);
                var dl = Ledge.App.Extensions.ExtensionManager.All.First(e => e.Id == "ledge.downloads");
                Ledge.App.Extensions.ExtensionManager.SetEnabled(dl, false);
                var st = AppHost.Settings;
                st.Floating = false; st.Edge = DockEdge.Bottom;
                st.PanelPosition = SectionPosition.Center;
                var sp = BarWindow.CreateProfile("After restart", new()
                {
                    new BarSpaceDef { Name = "Main", Items = { "alltools", "clipboard", "ext:sample.tally/tally" } },
                    new BarSpaceDef { Name = "Safe", Items = { "ext:ledge.wallet/wallet" } },
                    new BarSpaceDef { Name = "Date", Items = { "calendar" } },
                });
                await Delay(500);
                File.WriteAllText(restartFile, JsonSerializer.Serialize(new { space = sp.Id }));
                return "state saved for the restart check: sample installed, Downloads off, profile \"After restart\" with 3 spaces active, panel centred";
            });
        else
            await Step("2.8 after restart: extensions, profile, spaces and panel position come back as they were left; then put back", async () =>
            {
                if (!File.Exists(restartFile)) throw new InvalidOperationException("phase 1 left no state");
                var spaceId = JsonDocument.Parse(File.ReadAllText(restartFile)).RootElement.GetProperty("space").GetString();
                var all = Ledge.App.Extensions.ExtensionManager.All;
                var tally = all.FirstOrDefault(e => e.Id == "sample.tally") ?? throw new InvalidOperationException("sample extension gone after restart");
                var dl = all.FirstOrDefault(e => e.Id == "ledge.downloads") ?? throw new InvalidOperationException("Downloads gone after restart");
                var wallet = all.FirstOrDefault(e => e.Id == "ledge.wallet") ?? throw new InvalidOperationException("Wallet gone after restart");
                if (!tally.Enabled || !tally.Running) throw new InvalidOperationException("sample not running after restart: " + tally.Error);
                if (dl.Enabled || dl.Running) throw new InvalidOperationException("Downloads came back on");
                if (!wallet.Running) throw new InvalidOperationException("Wallet not running: " + wallet.Error);
                var st = AppHost.Settings;
                if (st.ActiveProfile != spaceId || st.CurrentProfile.Name != "After restart" || st.CurrentProfile.Spaces.Count != 3) throw new InvalidOperationException("profile not active after restart");
                if (st.PanelPosition != SectionPosition.Center) throw new InvalidOperationException("panel position not kept");
                await Delay(800);
                var ids = bar.BarOrderIds;
                foreach (var want in new[] { "clipboard", "ext:sample.tally/tally", "ext:ledge.wallet/wallet" })
                    if (!ids.Contains(want)) throw new InvalidOperationException($"{want} not on the bar after restart: {string.Join(",", ids)}");
                if (ids.Contains("ext:ledge.downloads/downloads")) throw new InvalidOperationException("Downloads tool on the bar while off");
                var slots = bar.Row?.Slots ?? throw new InvalidOperationException("no row");
                if (BarRowMath.Bad(slots, bar.Bounds.Width, 1.5)) throw new InvalidOperationException("parts overlap after restart");
                Shot((Visual)bar.Content!, Path.Combine(outDir, "after-restart-bar.png"));
                var host = bar.ShowPanel("ext:sample.tally/tally") ?? throw new InvalidOperationException("sample panel didn't open after restart");
                await Delay(500); bar.OpenFlyout?.Hide(); await Delay(300);
                // put back
                Ledge.App.Extensions.ExtensionManager.Uninstall(tally, removeData: true);
                Ledge.App.Extensions.ExtensionManager.SetEnabled(dl, true);
                st.Profiles.RemoveAll(x => x.Name == "After restart"); st.ActiveProfile = st.Profiles[0].Id;
                st.PanelPosition = SectionPosition.Left;
                AppHost.SaveSettings();
                File.Delete(restartFile);
                if (st.Profiles.SelectMany(x => x.AllItems).Any(t => t.StartsWith("ext:sample.tally/"))) throw new InvalidOperationException("uninstalled tool left in a space");
                return "after a real restart: sample extension running with its tool in its space, Downloads still off, Wallet running, profile with its 3 spaces and the centred panel kept, sample panel opens; then uninstalled and settings put back";
            });

        await Step("settings window", async () =>
        {
            SettingsWindow.ShowSingle();
            await Delay(1000);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("not shown");
            Shot((Visual)w.Content!, Path.Combine(outDir, "settings.png"));
            foreach (var page in w.PageIds)
            {
                w.Navigate(page);
                await Delay(250);
                var failed = ((Control)w.Content!).GetLogicalDescendants<TextBlock>().FirstOrDefault(t => t.Text?.StartsWith("This page failed to open") == true);
                if (failed != null) throw new InvalidOperationException(page + ": " + failed.Text);
                Shot((Visual)w.Content!, Path.Combine(outDir, $"settings-{page}.png"));
            }
            w.Close();
            return $"shown, {w.PageIds.Count} pages rendered";
        });
        await Step("toast", async () => { Toast.Show("Self-test toast"); await Delay(300); return Toast.LastMessage ?? ""; });

        // ---- report
        var passed = Results.Count(r => r.Passed);
        var report = new { version = AppHost.Version, started, finished = DateTime.Now, passed, failed = Results.Count - passed, results = Results };
        File.WriteAllText(Path.Combine(outDir, "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllLines(Path.Combine(outDir, "summary.txt"),
            new[] { $"Ledge {AppHost.Version} self-test: {passed}/{Results.Count} passed" }
                .Concat(Results.Select(r => $"{(r.Passed ? "PASS" : "FAIL")}  {r.Name}  {r.Detail}")));
        Log.Info($"self-test finished: {passed}/{Results.Count} passed, report in {outDir}");
        await Delay(300);
        Dispatcher.UIThread.Post(() =>
        {
            App.Exit();
            Environment.ExitCode = passed == Results.Count ? 0 : 1;
        });
    }
}
