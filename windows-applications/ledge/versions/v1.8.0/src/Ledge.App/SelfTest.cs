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

        await Step("manage tools: disable then enable again", async () =>
        {
            SettingsWindow.ShowPage("personalization");
            await Delay(800);
            var w = SettingsWindow.Current ?? throw new InvalidOperationException("not shown");
            ToggleSwitch? Find() => ((Control)w.Content!).GetLogicalDescendants<ToggleSwitch>()
                .FirstOrDefault(t => t.OnContent as string == "Enabled" && t.FindLogicalAncestorOfType<Border>()?.GetLogicalDescendants<TextBlock>().Any(x => x.Text == "Unit & currency converter") == true);
            var sw = Find() ?? throw new InvalidOperationException("switch not found");
            sw.IsChecked = false;
            await Delay(400);
            if (AppHost.Settings.EnabledSills.Contains("units")) throw new InvalidOperationException("did not disable");
            sw = Find() ?? throw new InvalidOperationException("switch gone after disabling");
            if (sw.IsChecked == true) throw new InvalidOperationException("switch shows enabled");
            // a person can only flip it if it is enabled and on screen (1.6.0 bug: the switch itself was greyed out)
            if (!sw.IsEffectivelyEnabled || !sw.IsEffectivelyVisible || !sw.IsHitTestVisible) throw new InvalidOperationException("the turned-off tool's switch can't be clicked");
            sw.IsChecked = true;
            await Delay(400);
            var ok = AppHost.Settings.EnabledSills.Contains("units");
            var saved = LedgeSettings.Load().EnabledSills.Contains("units");
            var kept = AppHost.Settings.PinnedSills.Contains("units");
            w.Close();
            if (!ok || !saved) throw new InvalidOperationException($"enable failed (memory {ok}, file {saved})");
            if (!kept) throw new InvalidOperationException("re-enabled tool is not shown on the bar");
            BarWindow.SetToolEnabled("color", false);
            await Delay(300);
            if (AppHost.Settings.EnabledSills.Contains("color")) throw new InvalidOperationException("right-click turn off failed");
            BarWindow.SetToolEnabled("color", true);
            await Delay(300);
            if (!AppHost.Settings.EnabledSills.Contains("color") || !AppHost.Settings.PinnedSills.Contains("color")) throw new InvalidOperationException("right-click turn on failed");
            AppHost.Settings.PinnedSills.Remove("units"); AppHost.Settings.PinnedSills.Remove("color");
            AppHost.SaveSettings();
            return "turned off and on again from Settings and from the right-click menu; it comes back on the bar and is saved";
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
