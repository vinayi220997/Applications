using Avalonia.Threading;
using Ledge.App.Platform;
using Ledge.Core;

namespace Ledge.App;

/// <summary>Shared services for the whole app (one instance per process).</summary>
public static class AppHost
{
    /// <summary>Full version, with the UI suffix when there is one (e.g. 2.6.0_UI1). App/feature changes bump the number,
    /// UI-only changes bump the _UI suffix.</summary>
    public static string Version
    {
        get
        {
            var info = (Attribute.GetCustomAttribute(typeof(AppHost).Assembly, typeof(System.Reflection.AssemblyInformationalVersionAttribute)) as System.Reflection.AssemblyInformationalVersionAttribute)?.InformationalVersion;
            if (!string.IsNullOrEmpty(info)) return info.Split('+')[0];
            return typeof(AppHost).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        }
    }

    public static LedgeSettings Settings { get; private set; } = new();
    public static IPlatform Platform { get; private set; } = null!;
    public static ClipboardHistory Clipboard { get; private set; } = null!;
    public static LauncherStore Launcher { get; private set; } = null!;
    public static ReminderService Reminders { get; private set; } = null!;
    public static PomodoroTimer Pomodoro { get; private set; } = null!;
    public static CommandStore Commands { get; private set; } = null!;
    public static WorldClockStore WorldClocks { get; private set; } = null!;
    public static CurrencyService Currency { get; private set; } = null!;
    public static UrlShortener Shortener { get; private set; } = null!;
    public static AiClient Ai { get; private set; } = null!;
    public static TeamsClient Teams { get; private set; } = null!;
    public static List<string> RecentColors { get; private set; } = new();
    public static KeepAwake Awake { get; private set; } = null!;
    /// <summary>When each tool was last used, for the smart bar.</summary>
    public static ActivityTracker Activity { get; } = new();

    public static event Action? SettingsChanged;
    /// <summary>Fires every second on the UI thread.</summary>
    public static event Action? Tick;

    public static PerfSample? LastPerf { get; private set; }
    public static readonly List<PerfSample> PerfHistory = new();
    public static MediaInfo? Media { get; private set; }

    /// <summary>Text currently selected in another app (Windows only), or null.</summary>
    public static SelectionWatcher.Selection? Selection { get; private set; }
    public static event Action? SelectionChanged;
    static SelectionWatcher? _selection;

    /// <summary>Best text to pre-fill a tool with: the current selection, else the clipboard.</summary>
    public static async Task<string?> SuggestedTextAsync() => Selection?.Text ?? await Platform.GetClipboardTextAsync();

    static DispatcherTimer? _timer;

    /// <summary>
    /// 3.0 (I6): before 3.0 converts anything, the old settings file is copied once to settings-before-3.0.json
    /// (restore = close Ledge, copy it back over settings.json).
    /// </summary>
    /// <summary>True while Refresh runs (a second press is ignored).</summary>
    public static bool Refreshing { get; private set; }
    public static event Action? RefreshingChanged;

    /// <summary>
    /// 3.0 (F1): saves the settings, starts again any tool that failed, and rebuilds the bar and its place on the screen.
    /// Nothing is reset or deleted. Returns false if a refresh was already running.
    /// </summary>
    public static async Task<bool> RefreshAsync()
    {
        if (Refreshing) return false;
        Refreshing = true; RefreshingChanged?.Invoke();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await Task.Delay(50);   // let the spinner show
            Settings.Save();
            var restarted = Extensions.ExtensionManager.RestartFailed();
            Settings.Normalize();
            App.Bar?.ReloadSills();
            App.Bar?.Dock();
            SettingsChanged?.Invoke();
            Log.Info($"refresh done in {sw.ElapsedMilliseconds} ms, {restarted} tool(s) restarted");
            Ui.Toast.Show(restarted > 0 ? $"Refreshed. {restarted} tool{(restarted == 1 ? " was" : "s were")} started again." : "Refreshed.", seconds: 2);
            return true;
        }
        catch (Exception ex) { Log.Error("refresh", ex); Ui.Toast.Show("Refresh didn't finish: " + ex.Message, error: true); return true; }
        finally { Refreshing = false; RefreshingChanged?.Invoke(); }
    }

    static void BackupBefore30()
    {
        try
        {
            var path = LedgeSettings.DefaultPath;
            var backup = AppPaths.File("settings-before-3.0.json");
            if (!File.Exists(path) || File.Exists(backup)) return;
            if (File.ReadAllText(path).Contains("\"toolSwitchVersion\": 1")) return;   // already a 3.0 file
            File.Copy(path, backup);
            Log.Info("3.0: saved the old settings to " + backup);
        }
        catch (Exception ex) { Log.Error("settings backup before 3.0", ex); }
    }

    public static void Init(IPlatform platform)
    {
        Platform = platform;
        Extensions.ExtensionManager.Prepare();   // extension tools must be known before settings are read
        BackupBefore30();
        Settings = LedgeSettings.Load();
        try { Extensions.ExtensionManager.MigrateToolSwitches(Settings); } catch (Exception ex) { Log.Error("3.0 tool switch migration", ex); }
        Clipboard = new ClipboardHistory(Settings.ClipboardLimit);
        Launcher = new LauncherStore();
        Reminders = new ReminderService();
        Commands = new CommandStore();
        WorldClocks = new WorldClockStore();
        Currency = new CurrencyService();
        Shortener = new UrlShortener();
        Ai = new AiClient();
        Awake = new KeepAwake(Settings.Awake, (sys, disp) => Platform.SetKeepAwake(sys, disp), historyPath: AppPaths.File("awake-history.json"));
        Awake.Changed += () => { Settings.Awake = Awake.Options; Settings.Save(); };
        Awake.Warning += left => { if (Settings.Awake.WarnMinutes > 0) Ui.Toast.Show($"Keep Awake ends in {Math.Ceiling(left.TotalMinutes):0} min. Open Keep Awake to extend it.", seconds: 10); };
        Awake.Ended += reason => { if (Settings.Awake.NotifyStartStop) Ui.Toast.Show("Keep Awake is off: " + reason.ToLowerInvariant() + ". Your PC can sleep normally again.", seconds: 8); };
        Models = new AiModelStore();
        if (Models.MigrateAiWriting(Settings)) { Models.Save(); Settings.Save(); }
        RecentColors = JsonStore.Load<List<string>>(AppPaths.File("colors.json"));
        Pomodoro = new PomodoroTimer();
        ApplyPomodoroSettings();
        CopyDeckService.Init();
        Activity.Window = TimeSpan.FromMinutes(Settings.ActiveToolMinutes);
        Teams = new TeamsClient(() => Settings.TeamsToken, token => Dispatcher.UIThread.Post(() => { Settings.TeamsToken = token; Settings.Save(); }));

        platform.Copied += (item, png) => RecordCopy(item, png);
    }

    /// <summary>Records one copy in clipboard history (and Copy Deck when it's collecting). Called for every copy the
    /// platform reports, including Copy buttons inside Ledge; never for Ledge's own pastes or restores.</summary>
    public static ClipItem? RecordCopy(ClipItem item, byte[]? png)
    {
        ClipItem? added = null;
        try
        {
            if (png != null) item.ImageFile = Clipboard.SaveImage(png);
            if (item.Kind == ClipKind.Files && item.Files is { Count: > 0 } files)
            {
                // one history item per Explorer copy: the paths, their total size and a preview (picture or file icon)
                item.FileBytes = ClipFiles.TotalBytes(files);
                var thumb = ClipFiles.Thumbnail(files) ?? Platform.FileIconPng(files[0]);
                if (thumb != null) item.ThumbFile = Clipboard.SaveImage(thumb);
            }
            added = Clipboard.Add(item);
        }
        catch (Exception ex) { Log.Error("clipboard add", ex); }
        // Copy Deck keeps its own copy (and its own image file), so trimming the history never touches a deck.
        try { CopyDeckService.OnCopied(item, png); }
        catch (Exception ex) { Log.Error("deck collect", ex); }
        return added;
    }

    public static void Start()
    {
        Platform.StartClipboardWatch();
        if (Settings.EnabledSills.Contains("meeting")) Teams.Start(Version);
        if (OperatingSystem.IsWindows() && Settings.SelectionActions)
        {
            try
            {
                _selection = new SelectionWatcher();
                _selection.Changed += s => { Selection = s; SelectionChanged?.Invoke(); };
            }
            catch (Exception ex) { Log.Error("selection watcher start", ex); }
        }
        try { Awake.Restore(); } catch (Exception ex) { Log.Error("keep awake restore", ex); }
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, async (_, _) => await OnTick());
        _timer.Start();
    }

    static int _tickCount;

    static async Task OnTick()
    {
        _tickCount++;
        try
        {
            Platform.PollForeground();
            LastPerf = Platform.SamplePerf();
            PerfHistory.Add(LastPerf);
            if (PerfHistory.Count > 60) PerfHistory.RemoveAt(0);
            Pomodoro.Tick();
            Awake.Tick(Platform.GetPowerState());
            foreach (var r in Reminders.CollectDue()) { if (r.Kind == ReminderKind.Alarm) Ui.AlarmAlertWindow.Show(r); else Ui.ReminderAlert.Show(r); }
            if (_tickCount % 2 == 0 && Settings.EnabledSills.Contains("media")) Media = await Platform.GetMediaAsync();
        }
        catch (Exception ex) { Log.Error("tick", ex); }
        Tick?.Invoke();
    }

    public static void ApplyPomodoroSettings()
    {
        Pomodoro.Focus = TimeSpan.FromMinutes(Settings.PomodoroWorkMinutes);
        Pomodoro.ShortBreak = TimeSpan.FromMinutes(Settings.PomodoroShortBreakMinutes);
        Pomodoro.LongBreak = TimeSpan.FromMinutes(Settings.PomodoroLongBreakMinutes);
        Pomodoro.RoundsBeforeLongBreak = Settings.PomodoroRoundsBeforeLongBreak;
    }

    /// <summary>Settings › General › Reset: every setting back to its default (histories, lists and files stay).</summary>
    public static void ResetSettings(LedgeSettings? to = null)
    {
        var fresh = to ?? new LedgeSettings();
        fresh.Normalize();
        Settings = fresh;
        Awake.Options = Settings.Awake;
        SaveSettings();
        App.RegisterHotkey();
    }

    public static void SaveSettings()
    {
        Settings.Normalize();
        Settings.Save();
        Clipboard.Limit = Settings.ClipboardLimit;
        ApplyPomodoroSettings();
        CopyDeckService.ApplySettings();
        Activity.Window = TimeSpan.FromMinutes(Settings.ActiveToolMinutes);
        try { Platform.SetAutoStart(Settings.StartWithWindows); } catch (Exception ex) { Log.Error("autostart", ex); }
        Ui.Win11.ApplyAccent();
        SettingsChanged?.Invoke();
    }

    public static void AddRecentColor(string hex)
    {
        RecentColors.Remove(hex);
        RecentColors.Insert(0, hex);
        if (RecentColors.Count > 12) RecentColors.RemoveRange(12, RecentColors.Count - 12);
        JsonStore.Save(AppPaths.File("colors.json"), RecentColors);
    }

    // ------------------------------------------------------------------ AI models

    public static AiModelStore Models { get; private set; } = null!;
    public static event Action? ModelsChanged;

    public static void SaveModels() { Models.Save(); ModelsChanged?.Invoke(); }

    /// <summary>A connection's API key, decrypted only when a request is sent (DPAPI on Windows).</summary>
    public static string ConnectionKey(AiConnection c) => string.IsNullOrEmpty(c.KeyProtected) ? "" : Platform.Unprotect(c.KeyProtected);
    public static void SetConnectionKey(AiConnection c, string key) => c.KeyProtected = string.IsNullOrWhiteSpace(key) ? "" : Platform.Protect(key.Trim());

    public static bool AiWritingReady => Models.ModelFor(AiTask.Writing) != null;

    public static string AiWritingLabel => Models.ModelFor(AiTask.Writing) is { } m
        ? $"{m.Name} ({Models.Connection(m.ConnectionId)?.Name})" : "no model chosen";

    /// <summary>Runs an AI writing instruction with the model chosen for AI writing in Settings › AI Models.</summary>
    public static async Task<string> AiWriteAsync(string instruction, string text, CancellationToken ct = default)
    {
        var m = Models.ModelFor(AiTask.Writing) ?? throw new InvalidOperationException("Choose a model for AI writing in Settings › AI Models first.");
        var c = Models.Connection(m.ConnectionId) ?? throw new InvalidOperationException("The AI writing model's connection was removed.");
        Log.Info($"AI writing with {m.Name} via {c.Name}");
        return await Ai.RunAsync(c.ChatUrl, c.NeedsKey ? ConnectionKey(c) : "", m.Name, instruction, text, ct, requireKey: c.NeedsKey);
    }
}
