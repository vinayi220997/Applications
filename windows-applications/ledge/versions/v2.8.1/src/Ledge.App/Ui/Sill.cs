using Ledge.App.Ui.Images;
using Avalonia.Controls;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>One item on the bar: an icon, optional live text, optional inline controls, and a popup panel.</summary>
public abstract class Sill
{
    public abstract string Id { get; }
    public abstract string Title { get; }
    public abstract MaterialIconKind Icon { get; }
    public virtual string Description => DefaultDescriptions.TryGetValue(Id, out var d) ? d : "";

    static readonly Dictionary<string, string> DefaultDescriptions = new()
    {
        ["clipboard"] = "Everything you copied: text, links, colours, pictures and files. Search, pin and paste back",
        ["launcher"] = "App Groups open apps, files, links and tools with one click; Tab Groups put up to 5 tools in one tab",
        ["media"] = "What's playing, with previous, play/pause and next",
        ["meeting"] = "Teams meeting controls: mute, camera, hand, reactions, leave",
        ["perf"] = "CPU, memory and GPU use with one-minute graphs",
        ["reminder"] = "Quick reminders with a countdown on the bar",
        ["pomodoro"] = "Focus timer with short and long breaks",
        ["units"] = "Units and 150+ currencies, from typed or copied text",
        ["url"] = "Open links in any browser, shorten them, make QR codes",
        ["devtools"] = "JSON, YAML, XML, Base64, URL/HTML encoding, hashes, GUIDs, Unix time",
        ["text"] = "Change case, clean up lines, count words, optional AI writing",
        ["color"] = "Pick any colour on screen and copy it as HEX, RGB or HSL",
        ["browser"] = "Zoom buttons while a browser is in front",
        ["commands"] = "Run your saved commands and scripts",
        ["calendar"] = "Clock and calendar, with upcoming events",
        ["selection"] = "Actions for text you select in any app",
        ["finder"] = "Find words in long text",
        ["files"] = "Zip, PDF and text-file tools for files you drop",
        ["meetings"] = "Upcoming meetings with Join buttons",
    };

    /// <summary>Context awareness: false hides the sill when "hide idle sills" is on.</summary>
    public virtual bool IsRelevant => true;

    /// <summary>Doing something right now (music playing, timer running, in a meeting…): the smart bar keeps it in front.</summary>
    public virtual bool IsLive => false;

    /// <summary>Short live text shown beside the icon (e.g. "CPU 12%"), or null.</summary>
    public virtual string? BarText => null;

    /// <summary>Extra controls shown on the bar itself (e.g. play/pause); null for none.</summary>
    public virtual Control? CreateInline(bool vertical) => null;

    /// <summary>Content of the popup opened from the bar button.</summary>
    public abstract Control CreatePanel();

    /// <summary>Panels that may show secrets are hidden from screenshots and screen sharing when enabled.</summary>
    public virtual bool SensitivePanel => false;

    /// <summary>Parts of this tool open in their own window (marked in tab menus and group editors).</summary>
    public virtual bool OpensWindows => false;

    /// <summary>Files dropped on the bar: return true if this sill took them.</summary>
    public virtual bool AcceptDrop(IReadOnlyList<string> files) => false;

    public static IReadOnlyList<Sill> CreateAll() => BuiltIn().Concat(Extensions.ExtensionManager.Sills()).ToList();

    static Sill[] BuiltIn() => new Sill[]
    {
        new SelectionSill(), new ClipboardSill(), new CopyDeckSill(), new LauncherSill(), new MediaSill(), new MeetingSill(), new PerfSill(), new ReminderSill(), new PomodoroSill(),
        new UnitsSill(), new UrlSill(), new ImageSill(), new FilesSill(), new FinderSill(), new DevToolsSill(), new TextSill(), new ColorSill(), new BrowserSill(),
        new CommandsSill(), new MeetingsSill(), new CalendarSill(), new KeepAwakeSill(), new RulerSill(), new ScreenshotSill(), new ScreenTextSill(), new RecordingSill(), new CurrencySill(),
    };
}
