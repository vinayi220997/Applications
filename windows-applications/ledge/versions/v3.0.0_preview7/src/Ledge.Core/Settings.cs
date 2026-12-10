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

/// <summary>2.7 "space" (a named set of tools). Only read to move old settings into profiles.</summary>
public sealed class BarSpace
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Space";
    public List<string> Tools { get; set; } = new();
}

public enum ProfilePicture { Letter, Icon, Image }

/// <summary>A space (2.8): one container on the bar holding tools. Hug = as long as its tools; Fill = takes the free
/// length of the bar. Align places the tools inside the space (Left/Center/Right; top/middle/bottom on a side bar).</summary>
public sealed class BarSpaceDef
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Space";
    public SectionWidth Width { get; set; } = SectionWidth.Hug;
    public SectionPosition Align { get; set; } = SectionPosition.Left;
    /// <summary>Tool ids in order, plus <see cref="BarProfile.AllToolsItem"/> for the All tools button and "calendar" for the date.</summary>
    public List<string> Items { get; set; } = new();
    /// <summary>3.0 (F3): a hidden space keeps its tools but isn't on the bar (its tools are in All tools meanwhile).</summary>
    public bool Hidden { get; set; }
    /// <summary>
    /// 3.0 (Pinned / Smart): tools of <see cref="Items"/> that are Smart here: shown in this space only while in use.
    /// Every other tool in the space is Pinned (always shown). Tools from before this setting stay Pinned.
    /// </summary>
    public List<string> Smart { get; set; } = new();

    public bool IsSmart(string id) => Smart.Contains(id) && Items.Contains(id);
    public bool IsPinned(string id) => Items.Contains(id) && !Smart.Contains(id);

    /// <summary>Puts a tool in this space as Pinned or Smart (keeping its place when it is already here).</summary>
    public void Set(string id, bool pinned)
    {
        if (!Items.Contains(id)) Items.Add(id);
        Smart.Remove(id);
        if (!pinned && id != BarProfile.AllToolsItem) Smart.Add(id);
    }

    public void Remove(string id) { Items.Remove(id); Smart.Remove(id); }
}

/// <summary>A profile (2.8): its own picture, name and tagline (shown in the profile space) and its own spaces.</summary>
public sealed class BarProfile
{
    public const string AllToolsItem = "alltools";
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Default";
    public string Tagline { get; set; } = "";
    public ProfilePicture Picture { get; set; } = ProfilePicture.Letter;
    /// <summary>Material icon name when Picture is Icon.</summary>
    public string Icon { get; set; } = "AccountCircle";
    /// <summary>Picture file (copied into Ledge's data folder) when Picture is Image.</summary>
    public string ImagePath { get; set; } = "";
    public string Color { get; set; } = "#2563EB";
    /// <summary>Show the profile space at the start of the bar (switching still works from the right-click menu).</summary>
    public bool ShowProfileSpace { get; set; } = true;
    public List<BarSpaceDef> Spaces { get; set; } = new();

    public IEnumerable<string> AllItems => Spaces.SelectMany(x => x.Items);
    /// <summary>The items of the spaces that are on the bar (not hidden).</summary>
    public IEnumerable<string> VisibleItems => Spaces.Where(x => !x.Hidden).SelectMany(x => x.Items);
    /// <summary>The space a tool is in, or null.</summary>
    public BarSpaceDef? SpaceOf(string item) => Spaces.FirstOrDefault(x => x.Items.Contains(item));
    /// <summary>Where used tools and new tools go: the space with the All tools button, else the first space.</summary>
    public BarSpaceDef? MainSpace => SpaceOf(AllToolsItem) ?? Spaces.FirstOrDefault();

    /// <summary>The bar as 2.6.0 had it: tools on the left (Fill), date on the right.</summary>
    public static BarProfile Standard(string name, IEnumerable<string> tools, bool withDate = true, SectionPosition toolsAlign = SectionPosition.Left) => new()
    {
        Name = name,
        Spaces =
        {
            new BarSpaceDef { Name = "Tools", Width = SectionWidth.Fill, Align = toolsAlign, Items = new[] { AllToolsItem }.Concat(tools.Where(t => t != "calendar" && t != AllToolsItem)).Distinct().ToList() },
            new BarSpaceDef { Name = "Date", Width = SectionWidth.Hug, Items = withDate ? new() { "calendar" } : new() },
        },
    };

    public BarProfile Clone(string name) => new()
    {
        Name = name, Tagline = Tagline, Picture = Picture, Icon = Icon, ImagePath = ImagePath, Color = Color, ShowProfileSpace = ShowProfileSpace,
        Spaces = Spaces.Select(x => new BarSpaceDef { Name = x.Name, Width = x.Width, Align = x.Align, Hidden = x.Hidden, Items = x.Items.ToList() }).ToList(),
    };

    /// <summary>
    /// 3.0 (B3): moves a tool to a place in a space of this profile (same space = reorder). index is where it goes in
    /// the target space's list as it is now (before the move); it is clamped. Returns false if nothing changed.
    /// </summary>
    public bool MoveItem(string item, BarSpaceDef from, BarSpaceDef to, int index)
    {
        if (!Spaces.Contains(from) || !Spaces.Contains(to)) return false;
        var old = from.Items.IndexOf(item);
        if (old < 0) return false;
        index = Math.Clamp(index, 0, to.Items.Count);
        if (from == to)
        {
            if (index > old) index--;               // the list is one shorter once the tool is lifted out
            if (index == old) return false;
            from.Items.RemoveAt(old);
            from.Items.Insert(index, item);
            return true;
        }
        var smart = from.Smart.Remove(item);        // Pinned or Smart moves with the tool
        if (to.Items.Contains(item))                // already in the target (allowed when "each tool only once" is off)
        {
            from.Items.RemoveAt(old);
            return true;
        }
        from.Items.RemoveAt(old);
        to.Items.Insert(index, item);
        if (smart) to.Smart.Add(item);
        return true;
    }

    /// <summary>The letter shown when Picture is Letter.</summary>
    public string Letter => string.IsNullOrWhiteSpace(Name) ? "?" : Name.Trim()[..1].ToUpperInvariant();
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
    public static void SetExtensionSills(IEnumerable<string> ids)
    {
        // 2.9: Ledge's own tools are extensions too, so only the installed ones exist
        var set = ids.ToHashSet();
        AllSills = BuiltInSills.Where(set.Contains).Concat(set.Where(i => i.StartsWith("ext:") && !BuiltInSills.Contains(i))).ToArray();
    }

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
    /// <summary>3.0: "Sync data" per extension id (missing = the extension's own default, normally on).</summary>
    public Dictionary<string, bool> SyncData { get; set; } = new();
    public bool IsSyncOn(string extensionId, bool defaultOn = true) => SyncData.TryGetValue(extensionId, out var on) ? on : defaultOn;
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
    /// <summary>2.7 settings, read once to make profiles.</summary>
    public BarSectionLayout? ToolsSection { get; set; }
    public BarSectionLayout? InfoSection { get; set; }
    public List<BarSpace>? Spaces { get; set; }
    public string? ActiveSpace { get; set; }
    public int SectionsVersion { get; set; } = 1;

    /// <summary>Profiles (2.8): each has its own spaces. The bar shows the active one.</summary>
    public List<BarProfile> Profiles { get; set; } = new();
    public string ActiveProfile { get; set; } = "";
    /// <summary>Where the row of spaces sits on the bar when the spaces don't fill it.</summary>
    public SectionPosition PanelPosition { get; set; } = SectionPosition.Left;
    /// <summary>A tool can be in only one space of a profile.</summary>
    public bool OneToolPerProfile { get; set; } = true;
    /// <summary>1 = profiles exist (older settings moved into them once).</summary>
    public int ProfilesVersion { get; set; } = 1;

    /// <summary>The profile the bar shows.</summary>
    public BarProfile CurrentProfile
    {
        get
        {
            if (Profiles.Count == 0) Profiles.Add(BarProfile.Standard("Default", EnabledSills.Where(PinnedSills.Contains)));
            return Profiles.FirstOrDefault(x => x.Id == ActiveProfile) ?? Profiles[0];
        }
    }
    /// <summary>The tool is in one of the active profile's spaces (it stays on the bar).</summary>
    /// <summary>Pinned: in a space of the current profile that is on the bar (3.0: hidden spaces don't count).</summary>
    public bool IsKept(string id) => CurrentProfile.VisibleItems.Contains(id);
    /// <summary>3.0: the tool is Pinned (always shown) in a visible space of the active profile.</summary>
    public bool IsPinned(string id) => CurrentProfile.Spaces.Any(x => !x.Hidden && x.IsPinned(id));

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

    // ---------------------------------------------------------------- Appearance (2.9.0_UI1)
    /// <summary>Colour theme preset: Windows, Midnight, Graphite, Ocean, Sunset, Rose, Forest, HighContrast.</summary>
    public string ThemePreset { get; set; } = "Windows";
    /// <summary>Compact density: tighter spacing and smaller controls.</summary>
    public bool CompactDensity { get; set; }
    /// <summary>Corner roundness of cards and buttons: Square, Rounded or Round.</summary>
    public string Corners { get; set; } = "Rounded";
    /// <summary>Text size in percent (90–125).</summary>
    public int TextScale { get; set; } = 100;
    /// <summary>Close a tool panel when clicking outside it (off: panels close only with ✕, the tool's button or Esc).</summary>
    public bool PanelsCloseOnOutsideClick { get; set; }
    /// <summary>3.0.0_UI1: tool icon style: Normal, Colourful (soft tinted tiles), 3D or Flat (emoji pictures).
    /// A tool without that style keeps its normal icon. See <see cref="Ledge.Core.ToolIconRules"/>.</summary>
    public string IconStyle { get; set; } = "Normal";

    // ---------------------------------------------------------------- Smart bar (1.5)
    /// <summary>Minimal bar: only kept tools are always shown; recently used ones come to the front for a while.</summary>
    public bool SmartBar { get; set; } = true;
    /// <summary>Tools that always stay on the smart bar.</summary>
    /// <summary>2.7's "kept on the bar" list. Since 2.8 the bar shows the profile's spaces; 3.0 reads this only to
    /// migrate old settings. "Pinned" now means "in a space of the active profile" (<see cref="IsKept"/>).</summary>
    public List<string> PinnedSills { get; set; } = new(DefaultPinned);
    /// <summary>3.0: 1 = tools are turned on and off only with their extension's switch (old per-tool "off" states moved there).</summary>
    public int ToolSwitchVersion { get; set; } = 0;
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
    /// <summary>Before 3.0 Copy Deck's own switch. Since 3.0 the extension switch decides; kept (always true) for old settings files and old extensions.</summary>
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

    // ---------------------------------------------------------------- Backup and Google Drive (2.9)
    /// <summary>Exporting a backup needs a Google sign-in (the backup is then uploaded to Drive as well).</summary>
    public bool BackupRequireGoogle { get; set; } = false;
    /// <summary>OAuth client id from the user's own Google Cloud project (not secret).</summary>
    public string GoogleClientId { get; set; } = "";
    /// <summary>The desktop client's secret and the refresh token, protected for the Windows user (DPAPI).</summary>
    public string GoogleClientSecretProtected { get; set; } = "";
    public string GoogleRefreshTokenProtected { get; set; } = "";
    /// <summary>The Google account the backups go to (shown only).</summary>
    public string GoogleAccountNote { get; set; } = "";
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
        if (!ToolIconRules.Styles.Contains(IconStyle)) IconStyle = "Normal";
        SyncData ??= new();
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
        ThemePreset = string.IsNullOrWhiteSpace(ThemePreset) ? "Windows" : ThemePreset;
        TextScale = Math.Clamp(TextScale, 90, 125);
        if (Corners is not ("Square" or "Rounded" or "Round")) Corners = "Rounded";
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
        // 3.0: every installed tool whose extension is on is on (the extension's switch is the only one)
        if (ToolSwitchVersion >= 1) EnabledSills.AddRange(AllSills.Where(id => !EnabledSills.Contains(id)));
        Profiles ??= new();
        if (ProfilesVersion < 1 || Profiles.Count == 0) MigrateToProfiles();
        NormalizeProfiles();
        // 3.0 (P5): the All tools button is an item in a space; the old switch that hid it everywhere moves there once
        if (!ShowToolsButton)
        {
            foreach (var p in Profiles) foreach (var sp in p.Spaces) sp.Items.Remove(BarProfile.AllToolsItem);
            ShowToolsButton = true;
        }
        if (string.IsNullOrWhiteSpace(ToggleHotkey)) ToggleHotkey = "Ctrl+Alt+Space";
        BaseCurrency = string.IsNullOrWhiteSpace(BaseCurrency) ? "USD" : BaseCurrency.ToUpperInvariant();
        FavoriteCurrencies = FavoriteCurrencies.Select(c => c.Trim().ToLowerInvariant()).Where(c => c.Length == 3).Distinct().ToList();
    }

    /// <summary>Makes profiles from older settings: the bar as it was (kept tools, date, centred/right tools from
    /// "Center tools" or 2.7's sections) becomes the Default profile; each 2.7 space becomes a profile of its own.</summary>
    void MigrateToProfiles()
    {
        var smart = SmartBar;
        var kept = smart ? EnabledSills.Where(id => PinnedSills.Contains(id)).ToList() : EnabledSills.ToList();
        var align = ToolsSection?.Position ?? (CenterTools ? SectionPosition.Center : SectionPosition.Left);
        if (SectionsVersion < 1 && CenterTools) align = SectionPosition.Center;
        var withDate = kept.Contains("calendar") || (!smart && EnabledSills.Contains("calendar"));
        var def = BarProfile.Standard("Default", kept, withDate, align);
        if (!ShowToolsButton) def.Spaces[0].Items.Remove(BarProfile.AllToolsItem);
        Profiles = new() { def };
        ActiveProfile = def.Id;
        foreach (var sp in Spaces ?? new())
        {
            if (sp == null) continue;
            var p = BarProfile.Standard(string.IsNullOrWhiteSpace(sp.Name) ? "Profile" : sp.Name.Trim(), sp.Tools ?? new(), withDate, align);
            Profiles.Add(p);
            if (sp.Id == ActiveSpace) ActiveProfile = p.Id;
        }
        CenterTools = false; SectionsVersion = 1;
        ToolsSection = null; InfoSection = null; Spaces = null; ActiveSpace = null;
        ProfilesVersion = 1;
    }

    void NormalizeProfiles()
    {
        Profiles = Profiles.Where(p => p != null && !string.IsNullOrWhiteSpace(p.Id)).GroupBy(p => p.Id).Select(g => g.First()).ToList();
        if (Profiles.Count == 0) Profiles.Add(BarProfile.Standard("Default", EnabledSills.Where(PinnedSills.Contains)));
        foreach (var p in Profiles)
        {
            p.Name = Clip(p.Name, "Profile", 40);
            p.Tagline = (p.Tagline ?? "").Trim(); if (p.Tagline.Length > 60) p.Tagline = p.Tagline[..60];
            p.Icon ??= "AccountCircle"; p.ImagePath ??= "";
            p.Color = NormalizeAccent(p.Color) is { Length: > 0 } c ? c : "#2563EB";
            if (!Enum.IsDefined(p.Picture)) p.Picture = ProfilePicture.Letter;
            p.Spaces = (p.Spaces ?? new()).Where(x => x != null).Take(20).ToList();
            var seen = new HashSet<string>();
            foreach (var sp in p.Spaces)
            {
                sp.Id = string.IsNullOrWhiteSpace(sp.Id) ? Guid.NewGuid().ToString("N")[..8] : sp.Id;
                sp.Name = Clip(sp.Name, "Space", 30);
                if (!Enum.IsDefined(sp.Width)) sp.Width = SectionWidth.Hug;
                if (!Enum.IsDefined(sp.Align)) sp.Align = SectionPosition.Left;
                // 3.0: a tool whose extension is off (or not installed now) keeps its place, so turning it on again puts it back there
                sp.Items = (sp.Items ?? new()).Where(i => i == BarProfile.AllToolsItem || AllSills.Contains(i) || KnownSills.Contains(i)).Distinct().ToList();
                // the All tools button exists once per profile; with "one tool per profile" every tool does
                sp.Items = sp.Items.Where(i => (i != BarProfile.AllToolsItem && !OneToolPerProfile) || seen.Add(i)).ToList();
                sp.Smart = (sp.Smart ?? new()).Where(sp.Items.Contains).Where(i => i != BarProfile.AllToolsItem).Distinct().ToList();
            }
        }
        if (Profiles.All(p => p.Id != ActiveProfile)) ActiveProfile = Profiles[0].Id;
        if (!Enum.IsDefined(PanelPosition)) PanelPosition = SectionPosition.Left;
    }

    static string Clip(string? v, string fallback, int max)
    {
        var t = (v ?? "").Trim();
        if (t.Length == 0) t = fallback;
        return t.Length > max ? t[..max] : t;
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
            if (json != null && !json.Contains("\"profilesVersion\"")) s.ProfilesVersion = 0;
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
