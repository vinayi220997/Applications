using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Ledge.App.Ui;

namespace Ledge.App;

public sealed class App : Application
{
    public static BarWindow? Bar { get; private set; }
    public static string[] Args { get; set; } = Array.Empty<string>();
    static TrayIcon? _tray;

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new Material.Icons.Avalonia.MaterialIconStyles(null));
        // Flat, compact buttons on the bar and in lists.
        Styles.Add(new Style(x => x.OfType<Button>().Class("bar"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, Brushes.Transparent),
                new Setter(Button.BorderThicknessProperty, new Thickness(0)),
                new Setter(Button.PaddingProperty, new Thickness(7, 5)),
                new Setter(Button.CornerRadiusProperty, new CornerRadius(8)),
                new Setter(Avalonia.Layout.Layoutable.VerticalAlignmentProperty, Avalonia.Layout.VerticalAlignment.Center),
            },
        });
        // Fluent popups: rounded, a hairline border, comfortable padding.
        Styles.Add(new Style(x => x.OfType<FlyoutPresenter>())
        {
            Setters =
            {
                new Setter(FlyoutPresenter.CornerRadiusProperty, new CornerRadius(10)),
                new Setter(FlyoutPresenter.PaddingProperty, new Thickness(12, 10, 6, 10)),
                new Setter(FlyoutPresenter.BorderThicknessProperty, new Thickness(1)),
                new Setter(FlyoutPresenter.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80))),
                new Setter(FlyoutPresenter.MaxWidthProperty, 520d),
                new Setter(FlyoutPresenter.MaxHeightProperty, 900d),
            },
        });
        // UI1: cards use the WinUI card tokens (light/dark) and follow theme changes live.
        Styles.Add(new Style(x => x.OfType<Border>().Class("card"))
        {
            Setters =
            {
                new Setter(Border.BackgroundProperty, new DynamicResourceExtension("LedgeCardBackground")),
                new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("LedgeCardStroke")),
                new Setter(Border.BorderThicknessProperty, new Thickness(1)),
            },
        });
        // Cards inside popups get a soft hover highlight.
        Styles.Add(new Style(x => x.OfType<Border>().Class("card").Class(":pointerover"))
        {
            Setters = { new Setter(Border.BackgroundProperty, new DynamicResourceExtension("LedgeCardBackgroundHover")) },
        });
        Win11Styles.Add(Styles);
        Win11.Install(this);
        Look.AddStyles(Styles);
        // live chips on the bar (copied text, colours, links): soft rounded pills
        Styles.Add(new Style(x => x.OfType<Button>().Class("chip"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, new DynamicResourceExtension("LedgeFill")),
                new Setter(Button.PaddingProperty, new Thickness(7, 2)),
                new Setter(Button.CornerRadiusProperty, new CornerRadius(13)),
                new Setter(Button.MinHeightProperty, 26d),
                new Setter(Button.MaxWidthProperty, 170d),
                new Setter(Button.MarginProperty, new Thickness(1, 0)),
                new Setter(Avalonia.Layout.Layoutable.VerticalAlignmentProperty, Avalonia.Layout.VerticalAlignment.Center),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("row"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, Brushes.Transparent),
                new Setter(Button.BorderThicknessProperty, new Thickness(0)),
                new Setter(Button.HorizontalContentAlignmentProperty, Avalonia.Layout.HorizontalAlignment.Left),
                new Setter(Button.PaddingProperty, new Thickness(6, 4)),
            },
        });
        RequestedThemeVariant = ThemeVariant.Default;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            AppHost.Start();
            var safe = Extensions.SafeStart.Begin();
            try { Extensions.ExtensionManager.StartAll(deferOptional: !Args.Contains("--selftest")); } catch (Exception ex) { Log.Error("extensions start", ex); }
            try { BuiltInActions.Start(); } catch (Exception ex) { Log.Error("actions start", ex); }
            Win11.ApplyAccent();
            Bar = new BarWindow();
            if (AppHost.Platform is Platform.FallbackPlatform fp) fp.TopLevelProvider = () => Bar;
            Bar.Show();
            RegisterHotkey();
            SetupTray();
            if (AppHost.Platform is Platform.WindowsPlatform wpl)
                wpl.LeftoverStripFound += px => Toast.Show($"Windows is still keeping a {px} px strip of the screen for a Ledge that was closed by force (usually by an update). That's the empty space beside the side panel or bar. Restarting Windows Explorer frees it; your open windows stay open.",
                    true, 20, "Restart Explorer", () => Task.Run(Platform.WindowsPlatform.RestartExplorer));
            ListenForExit();
            Log.Info($"Ledge {AppHost.Version} started on {AppHost.Platform.Name}");
            Avalonia.Threading.DispatcherTimer.RunOnce(Extensions.SafeStart.Succeeded, TimeSpan.FromSeconds(30));
            if (safe)
                Toast.Show("Ledge started in safe mode because it stopped during start twice. Only the extensions that come with Ledge are on"
                    + (Extensions.SafeStart.Suspect is { } sus ? $", and not {sus.Replace("bar:", "")} (it was loading when Ledge stopped)" : "")
                    + ". Restart Ledge to try everything again.", error: true, seconds: 15);
            if (Args.Contains("--first-run") || !File.Exists(Core.AppPaths.File("settings.json")))
            {
                AppHost.Settings.Save();
                Toast.Show($"Ledge is running. Click the Ledge logo for settings, press {AppHost.Settings.ToggleHotkey} to show or hide the bar.", seconds: 8);
            }
            var selftest = Array.IndexOf(Args, "--selftest");
            if (selftest >= 0) _ = SelfTest.RunAsync(selftest + 1 < Args.Length ? Args[selftest + 1] : Path.Combine(Path.GetTempPath(), "ledge-selftest"));
        }
        base.OnFrameworkInitializationCompleted();
    }

    public static void RegisterHotkey()
    {
        var failed = new List<string>();
        if (!AppHost.Platform.RegisterHotkey(1, AppHost.Settings.ToggleHotkey, () => Bar?.Toggle())) failed.Add(AppHost.Settings.ToggleHotkey);
        if (string.IsNullOrWhiteSpace(AppHost.Settings.ClipboardHotkey)) AppHost.Platform.UnregisterHotkey(2);
        else if (
            !AppHost.Platform.RegisterHotkey(2, AppHost.Settings.ClipboardHotkey, () => { if (Bar != null) { if (!Bar.IsVisible) Bar.Toggle(); Bar.Activate(); Bar.ShowPanel("clipboard"); } }))
            failed.Add(AppHost.Settings.ClipboardHotkey);
        for (var n = 1; n <= 9; n++)
        {
            var index = n - 1;
            if (AppHost.Settings.KeyboardNavigation) AppHost.Platform.RegisterHotkey(10 + n, "Win+Ctrl+" + n, () => Bar?.ActivateItem(index));
            else AppHost.Platform.UnregisterHotkey(10 + n);
        }
        if (failed.Count > 0 && OperatingSystem.IsWindows()) Toast.Show($"The shortcut {string.Join(" and ", failed)} is used by another app. Pick another in Settings.", error: true, seconds: 6);
        var deckProblems = CopyDeckService.RegisterHotkeys();
        if (deckProblems.Count > 0) Toast.Show("Copy Deck shortcuts not set: " + string.Join("; ", deckProblems) + ". Change them in Settings › Copy Deck.", error: true, seconds: 8);
    }

    void SetupTray()
    {
        try
        {
            var menu = new NativeMenu();
            NativeMenuItem Item(string header, Action a) { var i = new NativeMenuItem(header); i.Click += (_, _) => Ui.U.Safe(a); return i; }
            menu.Items.Add(Item("Show / hide bar", () => Bar?.Toggle()));
            // safety net: one click from the tray always brings a hidden or minimized island back to normal
            menu.Items.Add(Item("Show the island normally (Unhide + Maximize)", () =>
            {
                if (Bar is not { } b) return;
                if (!b.IsVisible) b.Toggle();
                b.SetIslandHidden(false);
                b.SetIslandMinimized(false);
            }));
            menu.Items.Add(Item("Settings…", SettingsWindow.ShowSingle));
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(Item("Exit", Exit));
            _tray = new TrayIcon { Icon = Bar?.Icon, ToolTipText = "Ledge", Menu = menu, IsVisible = true };
            _tray.Clicked += (_, _) => Bar?.Toggle();
            TrayIcon.SetIcons(this, new TrayIcons { _tray });
        }
        catch (Exception ex) { Log.Error("tray", ex); }
    }

    /// <summary>3.0 (B4): "Ledge.exe --exit" (used by the installer) asks the running Ledge to close properly, so it
    /// releases its reserved screen strips. Before 3.0 the installer force-closed it and Windows kept the strips.</summary>
    static void ListenForExit()
    {
        if (Args.Contains("--selftest")) return;
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ExitEventName);
        var t = new Thread(() => { ev.WaitOne(); Avalonia.Threading.Dispatcher.UIThread.Post(Exit); }) { IsBackground = true, Name = "exit request" };
        t.Start();
    }

    public static void Exit()
    {
        try { Ui.SidePanelWindow.CloseIfOpen(); } catch (Exception ex) { Log.Error("side panel on exit", ex); }
        try
        {
            AppHost.Platform.UnregisterHotkey(1); AppHost.Platform.UnregisterHotkey(2);
            CopyDeckService.UnregisterHotkeys();
            CopyDeckService.Flush();
            AppHost.Awake.Shutdown();
            Extensions.ExtensionManager.StopAll();
            if (Ui.RecordingService.Current is { } rec) { try { Task.Run(() => rec.StopAsync()).Wait(15000); } catch (Exception ex) { Log.Error("recording on exit", ex); } }
            if (Bar != null) AppHost.Platform.UndockBar(Bar);
            _ = AppHost.Teams.DisposeAsync();
        }
        catch { }
        if (_tray != null) _tray.IsVisible = false;
        (Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
