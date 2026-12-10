using System.Text.Json.Serialization;

namespace Ledge.Ext.Tasks;

/// <summary>Everything Tasks keeps: projects, statuses, categories, tasks and settings. Saved as one JSON file.</summary>
public sealed class TaskDb
{
    public int Format { get; set; } = 1;
    public List<Project> Projects { get; set; } = new();
    public List<StatusDef> Statuses { get; set; } = new();
    public List<CategoryDef> Categories { get; set; } = new();
    public List<TaskItem> Tasks { get; set; } = new();
    /// <summary>Ids of deleted items with the time, so private sync removes them on the other PCs too.</summary>
    public Dictionary<string, DateTime> Deleted { get; set; } = new();
    public TaskSettings Settings { get; set; } = new();
    /// <summary>When the lists of statuses and categories were last changed (they sync as one piece).</summary>
    public DateTime ListsModified { get; set; } = DateTime.UtcNow;

    public static TaskDb CreateDefault()
    {
        var db = new TaskDb();
        db.Statuses.AddRange(new[]
        {
            new StatusDef { Id = "todo", Name = "To do", Color = "#64748B" },
            new StatusDef { Id = "doing", Name = "In progress", Color = "#2563EB", Working = true },
            new StatusDef { Id = "review", Name = "Waiting review", Color = "#D97706" },
            new StatusDef { Id = "done", Name = "Done", Color = "#16A34A", Finished = true },
        });
        db.Categories.AddRange(new[]
        {
            new CategoryDef { Id = "work", Name = "Work", Color = "#7C3AED" },
            new CategoryDef { Id = "personal", Name = "Personal", Color = "#E11D48" },
            new CategoryDef { Id = "learning", Name = "Learning", Color = "#0891B2" },
        });
        return db;
    }
}

public sealed class Project
{
    public string Id { get; set; } = Ids.New();
    /// <summary>Short code in task ids, like WEB in WEB-12. Letters and digits, 2 to 6, upper case, unique.</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#2563EB";
    public List<Section> Sections { get; set; } = new();
    public int NextNumber { get; set; } = 1;
    public int Order { get; set; }
    public bool Archived { get; set; }
    public DateTime Modified { get; set; } = DateTime.UtcNow;
}

public sealed class Section
{
    public string Id { get; set; } = Ids.New();
    public string Name { get; set; } = "";
}

public sealed class StatusDef
{
    public string Id { get; set; } = Ids.New();
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#64748B";
    /// <summary>Counts as finished: ticking a task moves it here, and it stops showing in Today and alarms.</summary>
    public bool Finished { get; set; }
    /// <summary>"Start now" on an alarm moves the task here.</summary>
    public bool Working { get; set; }
}

public sealed class CategoryDef
{
    public string Id { get; set; } = Ids.New();
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#7C3AED";
}

public enum AlarmMode { None, AtStart, Before, At }

public sealed class Alarm
{
    public AlarmMode Mode { get; set; }
    /// <summary>For <see cref="AlarmMode.Before"/>: minutes before the start.</summary>
    public int Minutes { get; set; }
    /// <summary>For <see cref="AlarmMode.At"/>: the local time it rings.</summary>
    public DateTime? At { get; set; }
}

public sealed class TaskItem
{
    public string Id { get; set; } = Ids.New();
    public string ProjectId { get; set; } = "";
    /// <summary>The number in the task's id (WEB-12). Never reused within a project.</summary>
    public int Number { get; set; }
    public string? SectionId { get; set; }
    /// <summary>The task this is a subtask of, or null.</summary>
    public string? ParentId { get; set; }
    public string Title { get; set; } = "";
    public string StatusId { get; set; } = "";
    public string? CategoryId { get; set; }
    /// <summary>0 none, 1 low, 2 medium, 3 high.</summary>
    public int Priority { get; set; }
    /// <summary>Local times.</summary>
    public DateTime? Start { get; set; }
    public DateTime? End { get; set; }
    public Alarm Alarm { get; set; } = new();
    public DateTime? SnoozedUntil { get; set; }
    /// <summary>The alarm time that already rang (so it rings once).</summary>
    public DateTime? AlarmRangFor { get; set; }
    public List<Block> Notes { get; set; } = new();
    /// <summary>Other projects shown inside this task (with their progress).</summary>
    public List<string> LinkedProjects { get; set; } = new();
    public int Order { get; set; }
    public int FocusSeconds { get; set; }
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public DateTime Modified { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    /// <summary>Ids of this task in other calendars: "google", "microsoft", "ics" (an imported event's UID), "ics-feed".</summary>
    public Dictionary<string, string> External { get; set; } = new();
}

/// <summary>One piece of a task's description.</summary>
public sealed class Block
{
    public string Id { get; set; } = Ids.New();
    /// <summary>"text", "image", "file", "signature".</summary>
    public string Type { get; set; } = "text";
    /// <summary>text: the text (with **bold**, # headings, - lists, links and [[t:id]] links). signature: the typed name.</summary>
    public string Text { get; set; } = "";
    /// <summary>image/file/signature picture: a path relative to the files folder, or a full path when <see cref="Linked"/>.</summary>
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public long Size { get; set; }
    /// <summary>The file stays where it is on the PC (only a link is kept).</summary>
    public bool Linked { get; set; }
    public DateTime? SignedAt { get; set; }
}

public sealed class TaskSettings
{
    public bool IncludeInBackup { get; set; } = true;
    public bool Locked { get; set; }
    public int LockMinutes { get; set; } = 10;
    public int DefaultAlarmMinutes { get; set; } = 15;
    public int HideFinishedAfterDays { get; set; } = 7;
    public DayOfWeek WeekStart { get; set; } = DayOfWeek.Monday;
    public string Sound { get; set; } = "chime";
    public int CopyFilesUnderMb { get; set; } = 20;
    public string SignatureName { get; set; } = "";
    public string LastProjectId { get; set; } = "";
    public string View { get; set; } = "list";

    // private sync
    public bool SyncOn { get; set; }
    public string SyncFolder { get; set; } = "";
    /// <summary>The sync password, protected for this Windows user.</summary>
    public string SyncPasswordProtected { get; set; } = "";
    public DateTime? LastSync { get; set; }

    // calendars
    public CalendarAccount Google { get; set; } = new();
    public CalendarAccount Microsoft { get; set; } = new();
    public List<IcsFeed> Feeds { get; set; } = new();
    /// <summary>Calendar events of deleted tasks, removed at the next calendar sync: "google:&lt;id&gt;".</summary>
    public List<string> PendingEventDeletes { get; set; } = new();
}

public sealed class CalendarAccount
{
    public bool On { get; set; }
    public string ClientId { get; set; } = "";
    /// <summary>Protected for this Windows user.</summary>
    public string ClientSecretProtected { get; set; } = "";
    public string RefreshTokenProtected { get; set; } = "";
    public string Account { get; set; } = "";
    public string CalendarId { get; set; } = "primary";
    /// <summary>Projects whose timed tasks go to the calendar; empty = all projects.</summary>
    public List<string> Projects { get; set; } = new();
    /// <summary>Calendar events also come in as tasks (into <see cref="ImportProjectId"/>).</summary>
    public bool ImportEvents { get; set; }
    public string ImportProjectId { get; set; } = "";
    public DateTime? LastSync { get; set; }
    public string LastError { get; set; } = "";
}

public sealed class IcsFeed
{
    public string Url { get; set; } = "";
    public string Name { get; set; } = "";
    public string ProjectId { get; set; } = "";
    public DateTime? LastFetch { get; set; }
    public string LastError { get; set; } = "";
}

public static class Ids
{
    public static string New() => Guid.NewGuid().ToString("N")[..12];
}
