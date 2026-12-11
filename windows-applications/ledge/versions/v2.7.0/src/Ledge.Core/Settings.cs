namespace Ledge.Core;

public enum DockEdge { Bottom, Top, Left, Right }
public enum ThemeMode { System, Dark, Light }
public enum ReminderStyle { FullScreen, Popup }
public enum BarStyle { Full, Floating }
public enum Backdrop { Taskbar, Acrylic, Solid }
public enum DeckStartup { Off, On, RememberLast }
/// <summary>Where a bar section sits along the bar (Left = top on a vertical bar).</summary>
public enum SectionPosition { Left, Center, Right }
/// <summary>Hug: as long as its buttons. Fill: takes the free length of the bar.</summary>
public enum SectionWidth { Hug, Fill }

/// <summary>Position and width of one of the bar's two sections.</summary>
public sealed class BarSectionLayout
{
    public SectionPosition Position { get; set; } = SectionPosition.Left;
    public SectionWidth Width { get; set; } = SectionWidth.Hug;
    public BarSectionLayout Clone() => new() { Position = Position, Width = Width };
}

/// <summary>A named set of tools; while it's the active space the bar keeps only these tools (2.7).</summary>
public sealed class BarSpace
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Space";
    public List<string> Tools { get; set; } = new();
}

public sealed class LedgeSettings
{
    public static readonly string[] BuiltInSills =
    {
        "selection", "clipboard", "deck", "launcher", "media", "meeting", "perf", "reminder", "pomodoro",
        "units", "url", "image", "devtools", "text", "color", "browser", "commands", "finder", "files", "meetings", "calendar",
        "awake", "ruler", "screenshot", "ocr", "record", "currency",
    };

    /// <summary>Built-in tools plus the tools of the extensions that are turned on ("ext:publisher.name/tool").</summary>
    public static string[] AllSills { get; private set; } = BuiltInSills;

    /// <summary>Sets the extension tools that exist now (call before loading settings, and when extensions change).</summary>
    public static void SetExtensionSills(IEnumerable<string> ids) =>
        AllSills = BuiltInSills.Concat(ids.Where(i => i.StartsWith("ext:") && !BuiltInSills.Contains(i)).Distinct()).ToArray();

    public DockEdge Edge { get; set; } = DockEdge.Bottom;

    // ---------------------------------------------------------------- Floating island (1.6)
    /// <summary>Bar position "Floating": a movable island instead of a docked bar. <see cref="Edge"/> is kept for switching back.</summary>
    public bool Floating { get; set; } = false;
    public IslandOrientation IslandOrientation { get; set; } = IslandOrientation.Horizontal;
    public IslandSnap IslandSnap { get; set; } = IslandSnap.Free;
    /// <summary>Island centre as a fraction of the screen's work area (survives resolution and scaling changes).</summary>
    public double IslandX { get; set; } = 0.5;
    public double IslandY { get; set; } = 0.9;
    /// <summary>Where the minimized square sits (fractions too); negative = next to the island.</summary>
    public double IslandIconX { get; set; } = -1;
    public double IslandIconY { get; set; } = -1;
    public bool IslandHidden { get; set; } = false;
    public bool IslandMinimized { get; set; } = false;
    /// <summary>Hide mode: fade back after the pointer leaves (off: a reveal ends Hide mode).</summary>
    public bool IslandAutoTransparency { get; set; } = true;
    /// <summary>Opacity of the hidden island, in percent.</summary>
    public int IslandHiddenOpacity { get; set; } = 12;
    public int IslandRevealSeconds { get; set; } = 3;
    public int IslandFadeSeconds { get; set; } = 3;
    /// <summary>Minimize to the square after this many idle minutes (when enabled).</summary>
    public bool IslandAutoMinimize { get; set; } = false;
    public int IslandAutoMinimizeMinutes { get; set; } = 5;
    /// <summary>No longer used (the minimized square is fully visible unless hidden); kept so old settings files load.</summary>
    public int IslandIconOpacity { get; set; } = 75;
    public int MonitorIndex { get; set; } = 0;
    // ---- Maximum view: a side panel with tabs (Clipboard history, Copy Deck, and any tool added with +)
    /// <summary>"Right" (default) or "Left".</summary>
    public string ExpandedSide { get; set; } = "Right";
    /// <summary>Width of the side panel in DIPs (320–1000).</summary>
    public int ExpandedWidth { get; set; } = 460;
    /// <summary>Height as a percentage of the screen's work area, measured up from the bottom (40–100).</summary>
    public int ExpandedHeightPercent { get; set; } = 80;
    /// <summary>Tabs open in the side panel, in order: a tool id, or "group:&lt;id&gt;" for a Tab Group (2.0+).</summary>
    public List<string> ExpandedTabs { get; set; } = new();
    public string ExpandedActive { get; set; } = "clipboard";
    /// <summary>2 = tabs can be Tab Groups and the Clipboard group is an ordinary (closable) tab. Version 1 had fixed Clipboard/Deck tabs. Starts at 1 so both old files and new installs are upgraded by Normalize.</summary>
    public int TabsVersion { get; set; } = 1;
    /// <summary>"Reserve Screen Window": the Maximum view keeps its own strip of the screen (like the taskbar) so maximized windows and Ledge pop-ups don't overlap it.</summary>
    public bool ExpandedReserve { get; set; } = false;
    /// <summary>Crop ratios saved in the image editor ("W:H", in lowest terms).</summary>
    public List<string> CustomCropRatios { get; set; } = new();

    // ---------------------------------------------------------------- Keep Awake and Screen Ruler (2.4)
    public AwakeOptions Awake { get; set; } = new();
    public RulerOptions Ruler { get; set; } = new();
    public ScreenshotOptions Screenshot { get; set; } = new();
    public OcrOptions Ocr { get; set; } = new();
    public CurrencyOptions Currency { get; set; } = new();
    public RecordingOptions Recording { get; set; } = new();
    /// <summary>Show Ledge's own messages (errors are always shown).</summary>
    public bool ShowNotifications { get; set; } = true;
    /// <summary>Settings opens on the page you used last (otherwise on Home).</summary>
    public bool SettingsOpenLastPage { get; set; }
    public string LastSettingsPage { get; set; } = "home";
    // ---- Home dashboard
    /// <summary>How often each tool was opened, and when last.</summary>
    public Dictionary<string, int> ToolUses { get; set; } = new();
    public Dictionary<string, DateTime> ToolLastUsed { get; set; } = new();
    /// <summary>Bar thickness in device-independent pixels.</summary>
    public int Thickness { get; set; } = 30;
    /// <summary>2 = compact bar layout (1.2+). Older files with the old default height move to the compact height once.</summary>
    public int LayoutVersion { get; set; } = 2;
    /// <summary>Win+Ctrl+1..9 opens the nth tool on the bar.</summary>
    public bool KeyboardNavigation { get; set; } = true;
    /// <summary>Hide the bar and all its panels from screenshots, recordings and screen sharing.</summary>
    public bool ProtectFromCapture { get; set; } = false;
    public Backdrop Backdrop { get; set; } = Backdrop.Taskbar;
    /// <summary>Center the tools on the bar instead of starting at the left/top.</summary>
    public bool CenterTools { get; set; } = false;
    /// <summary>The tools section (all-tools button, spaces, tools). Default: Left, Hug. Replaces CenterTools in 2.7.</summary>
    public BarSectionLayout ToolsSection { get; set; } = new() { Position = SectionPosition.Left };
    /// <summary>The date and More section. Default: Right, Hug.</summary>
    public BarSectionLayout InfoSection { get; set; } = new() { Position = SectionPosition.Right };
    /// <summary>1 = sections exist (CenterTools moved into ToolsSection once).</summary>
    public int SectionsVersion { get; set; } = 1;
    /// <summary>Spaces: named sets of tools to switch between on the bar.</summary>
    public List<BarSpace> Spaces { get; set; } = new();
    /// <summary>Id of the space the bar shows; empty = all tools (the normal bar).</summary>
    public string ActiveSpace { get; set; } = "";
    /// <summary>The spaces button on the bar (shown once at least one space exists).</summary>
    public bool ShowSpacesButton { get; set; } = true;

    /// <summary>The active space, or null for the normal bar.</summary>
    public BarSpace? CurrentSpace => string.IsNullOrEmpty(ActiveSpace) ? null : Spaces.FirstOrDefault(x => x.Id == ActiveSpace);
    /// <summary>Tools that stay on the bar: the active space's tools, otherwise the kept (pinned) tools.</summary>
    public bool IsKept(string id) => CurrentSpace is { } sp ? sp.Tools.Contains(id) : PinnedSills.Contains(id);
    /// <summary>The grid button at the start of the bar (opens every tool; Win+Ctrl+number targets).</summary>
    public bool ShowToolsButton { get; set; } = true;
    /// <summary>The "…" button at the end; when hidden, right-click an empty spot on the bar.</summary>
    public bool ShowMoreButton { get; set; } = true;
    /// <summary>Clipboard in one popup instead of recent items on the bar.</summary>
    public bool ClipboardCompact { get; set; } = false;
    /// <summary>Reserve screen space like the taskbar (Windows app bar) instead of floating over windows.</summary>
    public bool ReserveSpace { get; set; } = true;
    public bool ShowLabels { get; set; } = false;
    public bool StartWithWindows { get; set; } = false;
    public string ToggleHotkey { get; set; } = "Ctrl+Alt+Space";
    /// <summary>Opens clipboard history from anywhere. Empty disables it.</summary>
    public string ClipboardHotkey { get; set; } = "Ctrl+Alt+V";
    public BarStyle Style { get; set; } = BarStyle.Full;
    /// <summary>Recent clipboard items shown as buttons on the bar (0 hides them).</summary>
    public int ClipboardItemsOnBar { get; set; } = 8;
    /// <summary>React to text selected in any app (Windows UI Automation).</summary>
    public bool SelectionActions { get; set; } = true;
    public List<string> CalendarFeeds { get; set; } = new();
    /// <summary>Tools this settings file already knows about; tools added in a newer version get switched on once.</summary>
    public List<string> KnownSills { get; set; } = new(AllSills);

    /// <summary>Tool ids that existed in 1.0.0, for files written before KnownSills existed.</summary>
    static readonly string[] V1Sills =
    {
        "clipboard", "launcher", "media", "meeting", "perf", "reminder", "pomodoro", "units", "url", "image", "devtools", "text", "color", "browser", "commands", "calendar",
    };
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    /// <summary>Accent colour as #RRGGBB; empty follows the Windows accent colour (2.6.0_UI1).</summary>
    public string AccentColor { get; set; } = "";

    // ---------------------------------------------------------------- Smart bar (1.5)
    /// <summary>Minimal bar: only kept tools are always shown; recently used ones come to the front for a while.</summary>
    public bool SmartBar { get; set; } = true;
    /// <summary>Tools that always stay on the smart bar.</summary>
    public List<string> PinnedSills { get; set; } = new(DefaultPinned);
    public static readonly string[] DefaultPinned = { "clipboard", "deck", "launcher", "calendar" };
    /// <summary>Minutes a used tool stays in front after its last use.</summary>
    public int ActiveToolMinutes { get; set; } = 10;
    /// <summary>Most tools in the "in use" section at once.</summary>
    public int MaxActiveTools { get; set; } = 5;
    /// <summary>Minutes a copied item stays on the bar (0 = until pushed out by newer copies).</summary>
    public int ClipboardVisibleMinutes { get; set; } = 30;
    /// <summary>Subtle motion when tools and copied items come and go.</summary>
    public bool Animations { get; set; } = true;

    // ---------------------------------------------------------------- Copy Deck (1.4)
    /// <summary>Copy Deck: collect several copies into a deck and paste them in order.</summary>
    public bool DeckEnabled { get; set; } = true;
    /// <summary>Whether collection is on when Ledge starts.</summary>
    public DeckStartup DeckStartup { get; set; } = DeckStartup.Off;
    /// <summary>Save decks after every change (off: only when Ledge exits).</summary>
    public bool DeckAutoSave { get; set; } = true;
    public int DeckMaxItems { get; set; } = 100;
    public bool DeckCollectText { get; set; } = true;
    public bool DeckCollectImages { get; set; } = true;
    public bool DeckCollectLinks { get; set; } = true;
    public bool DeckCollectFiles { get; set; } = true;
    public bool DeckClearAfterPaste { get; set; } = false;
    public bool DeckConfirmDelete { get; set; } = true;
    /// <summary>Storage limit for all decks (images included), in MB.</summary>
    public int DeckMaxStorageMb { get; set; } = 500;
    /// <summary>Wait after each Ctrl+V so the target app can read the clipboard before it changes.</summary>
    public int DeckPasteDelayMs { get; set; } = 350;
    /// <summary>Press Enter between pasted items so they land on separate lines.</summary>
    public bool DeckEnterBetween { get; set; } = true;
    // Defaults avoid Ctrl+Shift+C/D/V, which browsers, Office and terminals already use.
    public string DeckToggleHotkey { get; set; } = "Ctrl+Alt+Shift+C";
    public string DeckOpenHotkey { get; set; } = "Ctrl+Alt+Shift+D";
    public string DeckPasteAllHotkey { get; set; } = "Ctrl+Alt+Shift+V";
    public string DeckPasteNextHotkey { get; set; } = "Ctrl+Alt+Shift+P";
    public string DeckNewHotkey { get; set; } = "Ctrl+Alt+Shift+N";
    public string DeckSwitchHotkey { get; set; } = "Ctrl+Alt+Shift+Right";
    public List<string> EnabledSills { get; set; } = new(AllSills);
    /// <summary>Hide sills that have nothing to do right now (e.g. media controls when nothing plays).</summary>
    public bool ContextAware { get; set; } = true;

    public int ClipboardLimit { get; set; } = 100;
    public bool HideSensitiveClips { get; set; } = true;
    public bool ExcludeFromScreenCapture { get; set; } = true;

    public ReminderStyle ReminderStyle { get; set; } = ReminderStyle.FullScreen;

    public int PomodoroWorkMinutes { get; set; } = 25;
    public int PomodoroShortBreakMinutes { get; set; } = 5;
    public int PomodoroLongBreakMinutes { get; set; } = 15;
    public int PomodoroRoundsBeforeLongBreak { get; set; } = 4;

    public string BaseCurrency { get; set; } = "USD";
    public List<string> FavoriteCurrencies { get; set; } = new() { "usd", "eur", "gbp", "inr" };

    public bool Use24HourClock { get; set; } = false;
    public bool ShowSeconds { get; set; } = false;
    public bool ShowDate { get; set; } = true;
    public bool WeekStartsMonday { get; set; } = false;

    public bool ShowCpu { get; set; } = true;
    public bool ShowRam { get; set; } = true;
    public bool ShowGpu { get; set; } = false;

    public bool ShowMediaTitle { get; set; } = true;
    public string TeamsToken { get; set; } = "";

    public string AiEndpoint { get; set; } = "https://api.openai.com/v1/chat/completions";
    public string AiModel { get; set; } = "gpt-4o-mini";
    /// <summary>Stored encrypted for the current Windows user when possible (see App's SecretProtector).</summary>
    public string AiApiKeyProtected { get; set; } = "";

    /// <summary>Counts a use of a tool (Home dashboard).</summary>
    public void CountUse(string id, DateTime now)
    {
        ToolUses[id] = ToolUses.TryGetValue(id, out var n) ? n + 1 : 1;
        ToolLastUsed[id] = now;
    }

    /// <summary>Keeps "#RRGGBB" (upper case, # added); anything else becomes "" (follow Windows).</summary>
    public static string NormalizeAccent(string? value)
    {
        var v = (value ?? "").Trim().TrimStart('#');
        if (v.Length != 6 || !v.All(Uri.IsHexDigit)) return "";
        return "#" + v.ToUpperInvariant();
    }

    public void Normalize()
    {
        // Hand-edited files can contain nulls: fall back to defaults rather than failing to start.
        var d = new LedgeSettings();
        EnabledSills ??= d.EnabledSills;
        CustomCropRatios = CropMath.CleanRatios(CustomCropRatios);
        Awake ??= new(); Awake.Normalize();
        Ruler ??= new(); Ruler.Normalize();
        Screenshot ??= new(); Screenshot.Normalize();
        Ocr ??= new(); Ocr.Normalize();
        Currency ??= new(); Currency.Normalize();
        Recording ??= new(); Recording.Normalize();
        FavoriteCurrencies ??= d.FavoriteCurrencies;
        ToggleHotkey ??= d.ToggleHotkey;
        BaseCurrency ??= d.BaseCurrency;
        AiEndpoint ??= d.AiEndpoint;
        AiModel ??= d.AiModel;
        AiApiKeyProtected ??= "";
        TeamsToken ??= "";
        ClipboardHotkey ??= d.ClipboardHotkey;
        CalendarFeeds ??= new();
        ExpandedSide = ExpandedSide == "Left" ? "Left" : "Right";
        ExpandedWidth = Math.Clamp(ExpandedWidth, 320, 1000);
        ExpandedHeightPercent = Math.Clamp(ExpandedHeightPercent, 40, 100);
        ExpandedTabs ??= new();
        if (TabsVersion < 2)
        {
            // 1.9: Clipboard and Copy Deck were two fixed tabs; from 2.0 they're one "Clipboard" tab group.
            ExpandedTabs = ExpandedTabs.Where(t => t != "clipboard" && t != "deck").ToList();
            ExpandedTabs.Insert(0, "group:clipboard");
            if (ExpandedActive is null or "clipboard" or "deck") ExpandedActive = "group:clipboard";
            TabsVersion = 2;
        }
        ExpandedTabs = ExpandedTabs.Where(t => t != null && (AllSills.Contains(t) || (t.StartsWith("group:") && t.Length > 6))).Distinct().ToList();
        if (ExpandedActive == null || !ExpandedTabs.Contains(ExpandedActive)) ExpandedActive = ExpandedTabs.FirstOrDefault() ?? "";
        ToolUses ??= new(); ToolLastUsed ??= new();
        IslandX = double.IsFinite(IslandX) ? Math.Clamp(IslandX, 0, 1) : 0.5;
        IslandY = double.IsFinite(IslandY) ? Math.Clamp(IslandY, 0, 1) : 0.9;
        if (!double.IsFinite(IslandIconX) || IslandIconX > 1) IslandIconX = -1;
        if (!double.IsFinite(IslandIconY) || IslandIconY > 1) IslandIconY = -1;
        IslandHiddenOpacity = Math.Clamp(IslandHiddenOpacity, 5, 60);
        IslandIconOpacity = Math.Clamp(IslandIconOpacity, 30, 100);
        IslandRevealSeconds = Math.Clamp(IslandRevealSeconds, 2, 10);
        IslandFadeSeconds = Math.Clamp(IslandFadeSeconds, 2, 10);
        IslandAutoMinimizeMinutes = Math.Clamp(IslandAutoMinimizeMinutes, 1, 120);
        PinnedSills ??= new(DefaultPinned);
        PinnedSills = PinnedSills.Where(AllSills.Contains).Distinct().ToList();
        ActiveToolMinutes = Math.Clamp(ActiveToolMinutes, 1, 240);
        MaxActiveTools = Math.Clamp(MaxActiveTools, 1, 12);
        ClipboardVisibleMinutes = Math.Clamp(ClipboardVisibleMinutes, 0, 1440);
        AccentColor = NormalizeAccent(AccentColor);
        DeckToggleHotkey ??= ""; DeckOpenHotkey ??= ""; DeckPasteAllHotkey ??= "";
        DeckPasteNextHotkey ??= ""; DeckNewHotkey ??= ""; DeckSwitchHotkey ??= "";
        DeckMaxItems = Math.Clamp(DeckMaxItems, 5, 1000);
        DeckMaxStorageMb = Math.Clamp(DeckMaxStorageMb, 50, 10000);
        DeckPasteDelayMs = Math.Clamp(DeckPasteDelayMs, 100, 3000);
        ClipboardItemsOnBar = Math.Clamp(ClipboardItemsOnBar, 0, 20);
        Thickness = Math.Clamp(Thickness, 26, 96);
        ClipboardLimit = Math.Clamp(ClipboardLimit, 10, 1000);
        MonitorIndex = Math.Max(0, MonitorIndex);
        PomodoroWorkMinutes = Math.Clamp(PomodoroWorkMinutes, 1, 180);
        PomodoroShortBreakMinutes = Math.Clamp(PomodoroShortBreakMinutes, 1, 60);
        PomodoroLongBreakMinutes = Math.Clamp(PomodoroLongBreakMinutes, 1, 120);
        PomodoroRoundsBeforeLongBreak = Math.Clamp(PomodoroRoundsBeforeLongBreak, 1, 12);
        KnownSills ??= new();
        foreach (var id in AllSills.Where(id => !KnownSills.Contains(id)).ToList())
        {
            if (!EnabledSills.Contains(id))
            {
                // insert near its neighbour in the default order
                var idx = Array.IndexOf(AllSills, id);
                var before = AllSills.Take(idx).LastOrDefault(EnabledSills.Contains);
                EnabledSills.Insert(before == null ? 0 : EnabledSills.IndexOf(before) + 1, id);
            }
            KnownSills.Add(id);
        }
        EnabledSills = EnabledSills.Where(AllSills.Contains).Distinct().ToList();
        ToolsSection ??= new() { Position = SectionPosition.Left };
        InfoSection ??= new() { Position = SectionPosition.Right };
        if (!Enum.IsDefined(ToolsSection.Position)) ToolsSection.Position = SectionPosition.Left;
        if (!Enum.IsDefined(ToolsSection.Width)) ToolsSection.Width = SectionWidth.Hug;
        if (!Enum.IsDefined(InfoSection.Position)) InfoSection.Position = SectionPosition.Right;
        if (!Enum.IsDefined(InfoSection.Width)) InfoSection.Width = SectionWidth.Hug;
        if (SectionsVersion < 1)
        {
            if (CenterTools) ToolsSection.Position = SectionPosition.Center;
            CenterTools = false;
            SectionsVersion = 1;
        }
        Spaces ??= new();
        Spaces = Spaces.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Id)).GroupBy(x => x.Id).Select(g => g.First()).ToList();
        foreach (var sp in Spaces)
        {
            sp.Name = string.IsNullOrWhiteSpace(sp.Name) ? "Space" : sp.Name.Trim()[..Math.Min(40, sp.Name.Trim().Length)];
            sp.Tools = (sp.Tools ?? new()).Where(AllSills.Contains).Distinct().ToList();
        }
        ActiveSpace ??= "";
        if (ActiveSpace != "" && CurrentSpace == null) ActiveSpace = "";
        if (string.IsNullOrWhiteSpace(ToggleHotkey)) ToggleHotkey = "Ctrl+Alt+Space";
        BaseCurrency = string.IsNullOrWhiteSpace(BaseCurrency) ? "USD" : BaseCurrency.ToUpperInvariant();
        FavoriteCurrencies = FavoriteCurrencies.Select(c => c.Trim().ToLowerInvariant()).Where(c => c.Length == 3).Distinct().ToList();
    }

    public static string DefaultPath => AppPaths.File("settings.json");

    public static LedgeSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        var s = JsonStore.Load<LedgeSettings>(path);
        try
        {
            var json = File.Exists(path) ? File.ReadAllText(path) : null;
            if (json != null && !json.Contains("\"knownSills\"")) s.KnownSills = new(V1Sills);
            if (json != null && !json.Contains("\"sectionsVersion\"")) s.SectionsVersion = 0;
            if (json != null && !json.Contains("\"layoutVersion\""))
            {
                if (s.Thickness == 44) s.Thickness = 30;
                s.LayoutVersion = 2;
            }
        }
        catch { }
        s.Normalize();
        return s;
    }

    public void Save(string? path = null) => JsonStore.Save(path ?? DefaultPath, this);
}

/// <summary>Parses hotkeys like "Ctrl+Alt+Space" into Win32 modifier flags and a virtual-key code.</summary>
public static class HotkeyParser
{
    public const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModWin = 0x8;

    public static bool TryParse(string text, out uint modifiers, out uint vk)
    {
        modifiers = 0; vk = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = raw.ToLowerInvariant();
            switch (p)
            {
                case "ctrl": case "control": modifiers |= ModControl; continue;
                case "alt": modifiers |= ModAlt; continue;
                case "shift": modifiers |= ModShift; continue;
                case "win": case "windows": modifiers |= ModWin; continue;
            }
            if (vk != 0) return false;
            if (p.Length == 1 && char.IsLetterOrDigit(p[0])) vk = char.ToUpperInvariant(p[0]);
            else if (p == "space") vk = 0x20;
            else if (p.StartsWith('f') && int.TryParse(p[1..], out var f) && f is >= 1 and <= 24) vk = (uint)(0x70 + f - 1);
            else if (p == "`" || p == "backtick") vk = 0xC0;
            else if (p == "left") vk = 0x25;
            else if (p == "up") vk = 0x26;
            else if (p == "right") vk = 0x27;
            else if (p == "down") vk = 0x28;
            else return false;
        }
        return vk != 0 && modifiers != 0;
    }
}
