using Avalonia.Controls;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>One item on the bar: an icon, optional live text, optional inline controls, and a popup panel.</summary>
public abstract class Sill
{
    public abstract string Id { get; }
    public abstract string Title { get; }
    public abstract MaterialIconKind Icon { get; }
    public virtual string Description => "";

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

    /// <summary>Files dropped on the bar: return true if this sill took them.</summary>
    public virtual bool AcceptDrop(IReadOnlyList<string> files) => false;

    public static IReadOnlyList<Sill> CreateAll() => new Sill[]
    {
        new SelectionSill(), new ClipboardSill(), new CopyDeckSill(), new LauncherSill(), new MediaSill(), new MeetingSill(), new PerfSill(), new ReminderSill(), new PomodoroSill(),
        new UnitsSill(), new UrlSill(), new ImageSill(), new FilesSill(), new FinderSill(), new DevToolsSill(), new TextSill(), new ColorSill(), new BrowserSill(),
        new CommandsSill(), new MeetingsSill(), new CalendarSill(),
    };
}
