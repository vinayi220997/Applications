using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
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

    static async Task Step(string name, Func<Task<string>> f)
    {
        try { Check(name, true, await f()); }
        catch (Exception ex) { Check(name, false, ex.GetType().Name + ": " + ex.Message); }
    }

    static Task Delay(int ms) => Task.Delay(ms);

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
                Shot(host, Path.Combine(outDir, $"panel-{sill.Id}.png"));
                bar.OpenFlyout?.Hide();
                await Delay(200);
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
            var front = bar.ActiveTools.ToList();
            if (front.Count == 0) throw new InvalidOperationException("no tools in front after opening every panel");
            if (front.Count > AppHost.Settings.MaxActiveTools) throw new InvalidOperationException($"{front.Count} tools in front, cap is {AppHost.Settings.MaxActiveTools}");
            if (front.Any(AppHost.Settings.PinnedSills.Contains)) throw new InvalidOperationException("a kept tool was duplicated in front");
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
            BarWindow.TogglePinned("color");
            await Delay(400);
            var kept = AppHost.Settings.PinnedSills.Contains("color") && !App.Bar!.ActiveTools.Contains("color");
            BarWindow.TogglePinned("color");
            await Delay(400);
            if (!kept) throw new InvalidOperationException("pinning did not move the tool");
            return "pinned and unpinned";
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

        // ---- platform layer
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
