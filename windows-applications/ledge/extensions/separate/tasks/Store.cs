using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ledge.Ext.Tasks;

/// <summary>
/// The tasks database and every change to it. One instance lives as long as the extension. Nothing here touches the UI,
/// so it is the part the unit tests cover. Saving is debounced: <see cref="Dirty"/> is set, the extension saves on its tick.
/// </summary>
public sealed partial class Store
{
    public TaskDb Db { get; private set; }
    public bool Dirty { get; private set; }
    /// <summary>Raised after any change (on the thread that made it, which is the UI thread in Ledge).</summary>
    public event Action? Changed;
    public Func<DateTime> Now { get; set; } = () => DateTime.Now;

    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public Store(TaskDb? db = null)
    {
        Db = db ?? TaskDb.CreateDefault();
        Repair();
    }

    public void Touch() { Dirty = true; Changed?.Invoke(); }
    public void MarkSaved() => Dirty = false;
    public void Replace(TaskDb db) { Db = db; Repair(); Touch(); }

    /// <summary>Makes an older or hand-edited file safe to use.</summary>
    void Repair()
    {
        if (Db.Statuses.Count == 0) Db.Statuses.AddRange(TaskDb.CreateDefault().Statuses);
        if (!Db.Statuses.Any(s => s.Finished)) Db.Statuses[^1].Finished = true;
        foreach (var p in Db.Projects)
        {
            if (string.IsNullOrWhiteSpace(p.Key)) p.Key = MakeKey(p.Name, p.Id);
            var max = Db.Tasks.Where(t => t.ProjectId == p.Id).Select(t => t.Number).DefaultIfEmpty(0).Max();
            if (p.NextNumber <= max) p.NextNumber = max + 1;
        }
        foreach (var t in Db.Tasks)
        {
            if (Status(t.StatusId) == null) t.StatusId = Db.Statuses[0].Id;
            if (t.CategoryId != null && Category(t.CategoryId) == null) t.CategoryId = null;
            t.Alarm ??= new Alarm();
            t.Notes ??= new(); t.External ??= new(); t.LinkedProjects ??= new();
        }
        Db.Tasks.RemoveAll(t => Project(t.ProjectId) == null);
    }

    // ---------- lookups ----------

    public Project? Project(string? id) => id == null ? null : Db.Projects.FirstOrDefault(p => p.Id == id);
    public TaskItem? Task(string? id) => id == null ? null : Db.Tasks.FirstOrDefault(t => t.Id == id);
    public StatusDef? Status(string? id) => Db.Statuses.FirstOrDefault(s => s.Id == id);
    public CategoryDef? Category(string? id) => id == null ? null : Db.Categories.FirstOrDefault(c => c.Id == id);
    public Section? Section(TaskItem t) => Project(t.ProjectId)?.Sections.FirstOrDefault(s => s.Id == t.SectionId);
    public StatusDef FirstStatus => Db.Statuses.FirstOrDefault(s => !s.Finished) ?? Db.Statuses[0];
    public StatusDef DoneStatus => Db.Statuses.First(s => s.Finished);
    public StatusDef WorkingStatus => Db.Statuses.FirstOrDefault(s => s.Working) ?? Db.Statuses.FirstOrDefault(s => !s.Finished && s != FirstStatus) ?? FirstStatus;
    public bool IsFinished(TaskItem t) => Status(t.StatusId)?.Finished == true;

    public IEnumerable<Project> Projects => Db.Projects.Where(p => !p.Archived).OrderBy(p => p.Order).ThenBy(p => p.Name);
    public IEnumerable<TaskItem> TopTasks(Project p) => Db.Tasks.Where(t => t.ProjectId == p.Id && t.ParentId == null).OrderBy(t => t.Order).ThenBy(t => t.Number);
    public IEnumerable<TaskItem> Children(TaskItem t) => Db.Tasks.Where(c => c.ParentId == t.Id).OrderBy(c => c.Order).ThenBy(c => c.Number);
    public IEnumerable<TaskItem> AllDescendants(TaskItem t)
    {
        foreach (var c in Children(t)) { yield return c; foreach (var d in AllDescendants(c)) yield return d; }
    }
    public IEnumerable<TaskItem> AllTasks(Project p) => Db.Tasks.Where(t => t.ProjectId == p.Id);

    /// <summary>(finished, total) for a task's subtasks at every level.</summary>
    public (int Done, int Total) Progress(TaskItem t)
    {
        var all = AllDescendants(t).ToList();
        return (all.Count(IsFinished), all.Count);
    }

    public (int Done, int Total) Progress(Project p)
    {
        var all = AllTasks(p).ToList();
        return (all.Count(IsFinished), all.Count);
    }

    /// <summary>The id people see: WEB-12.</summary>
    public string Key(TaskItem t) => (Project(t.ProjectId)?.Key ?? "?") + "-" + t.Number;
    public static string LinkFor(string key) => "ledge://tasks/" + key;
    public string Link(TaskItem t) => LinkFor(Key(t));

    /// <summary>/Project/Section/Parent/Task.</summary>
    public string PathOf(TaskItem t)
    {
        var parts = new List<string>();
        for (var x = t; x != null; x = Task(x.ParentId)) parts.Insert(0, x.Title);
        var top = parts.Count > 0 ? TopOf(t) : t;
        var sec = Section(top);
        if (sec != null) parts.Insert(0, sec.Name);
        parts.Insert(0, Project(t.ProjectId)?.Name ?? "?");
        return "/" + string.Join("/", parts);
    }

    public TaskItem TopOf(TaskItem t) { while (Task(t.ParentId) is { } p) t = p; return t; }

    public IEnumerable<TaskItem> Ancestors(TaskItem t)
    {
        for (var p = Task(t.ParentId); p != null; p = Task(p.ParentId)) yield return p;
    }

    // ---------- finding by id, link or path ----------

    static readonly Regex KeyRx = new(@"^(?:ledge://tasks/)?([A-Za-z][A-Za-z0-9]{0,7})-(\d{1,6})/?$", RegexOptions.Compiled);

    /// <summary>A task from "WEB-12", "ledge://tasks/WEB-12" or "/Project/Section/Task". Null when nothing matches.</summary>
    public TaskItem? Find(string text)
    {
        text = (text ?? "").Trim().Trim('[', ']');
        if (text.StartsWith("t:")) return Task(text[2..]);
        var m = KeyRx.Match(text);
        if (m.Success)
        {
            var p = Db.Projects.FirstOrDefault(x => x.Key.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
            var n = int.Parse(m.Groups[2].Value);
            return p == null ? null : Db.Tasks.FirstOrDefault(t => t.ProjectId == p.Id && t.Number == n);
        }
        if (text.StartsWith("/"))
            return Db.Tasks.FirstOrDefault(t => PathOf(t).Equals(text.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
        return null;
    }

    public Project? FindProject(string text)
    {
        text = (text ?? "").Trim().Trim('[', ']');
        if (text.StartsWith("p:")) return Project(text[2..]);
        var t = text.Trim('/');
        return Db.Projects.FirstOrDefault(p => p.Key.Equals(t, StringComparison.OrdinalIgnoreCase))
            ?? Db.Projects.FirstOrDefault(p => p.Name.Equals(t, StringComparison.OrdinalIgnoreCase));
    }

    // ---------- links inside text ----------
    // Stored as [[t:<task id>]], [[p:<project id>]], [[s:<project id>/<section id>]] so renames never break them.
    // Shown for editing as [[WEB-12]], [[WEB]], [[WEB/Design]].

    public static readonly Regex StoredLinkRx = new(@"\[\[(t|p|s):([A-Za-z0-9]+)(?:/([A-Za-z0-9]+))?\]\]", RegexOptions.Compiled);
    static readonly Regex EditLinkRx = new(@"\[\[([^\[\]\n]{1,120})\]\]", RegexOptions.Compiled);

    public string ToEditText(string stored) => StoredLinkRx.Replace(stored, m =>
    {
        switch (m.Groups[1].Value)
        {
            case "t": return Task(m.Groups[2].Value) is { } t ? $"[[{Key(t)}]]" : "[[deleted task]]";
            case "p": return Project(m.Groups[2].Value) is { } p ? $"[[{p.Key}]]" : "[[deleted project]]";
            default:
                var pr = Project(m.Groups[2].Value);
                var s = pr?.Sections.FirstOrDefault(x => x.Id == m.Groups[3].Value);
                return pr != null && s != null ? $"[[{pr.Key}/{s.Name}]]" : "[[deleted section]]";
        }
    });

    public string FromEditText(string edit) => EditLinkRx.Replace(edit, m =>
    {
        var inner = m.Groups[1].Value.Trim();
        if (Find(inner) is { } t) return $"[[t:{t.Id}]]";
        var slash = inner.IndexOf('/');
        if (slash > 0 && FindProject(inner[..slash]) is { } pr &&
            pr.Sections.FirstOrDefault(s => s.Name.Equals(inner[(slash + 1)..].Trim(), StringComparison.OrdinalIgnoreCase)) is { } sec)
            return $"[[s:{pr.Id}/{sec.Id}]]";
        if (FindProject(inner) is { } p) return $"[[p:{p.Id}]]";
        return m.Value;
    });

    /// <summary>What a stored link shows as: the path (and the task id).</summary>
    public string LinkLabel(string kind, string id, string? sub)
    {
        switch (kind)
        {
            case "t": return Task(id) is { } t ? $"{PathOf(t)} {Key(t)}" : "deleted task";
            case "p": return Project(id) is { } p ? "/" + p.Name : "deleted project";
            default:
                var pr = Project(id); var s = pr?.Sections.FirstOrDefault(x => x.Id == sub);
                return pr != null && s != null ? $"/{pr.Name}/{s.Name}" : "deleted section";
        }
    }

    /// <summary>Tasks whose notes link to <paramref name="t"/>, or that are its linked project's tasks.</summary>
    public IEnumerable<TaskItem> LinksTo(TaskItem t)
    {
        var token = $"[[t:{t.Id}]]";
        return Db.Tasks.Where(x => x.Id != t.Id && x.Notes.Any(b => b.Type == "text" && b.Text.Contains(token)));
    }

    public IEnumerable<TaskItem> LinksTo(Project p)
    {
        var token = $"[[p:{p.Id}]]";
        return Db.Tasks.Where(x => x.LinkedProjects.Contains(p.Id) || x.Notes.Any(b => b.Type == "text" && b.Text.Contains(token)));
    }

    // ---------- views ----------

    public bool IsHidden(TaskItem t) =>
        IsFinished(t) && Db.Settings.HideFinishedAfterDays > 0 && t.FinishedAt is { } f &&
        (DateTime.UtcNow - f).TotalDays > Db.Settings.HideFinishedAfterDays;

    DateTime? When(TaskItem t) => t.Start ?? t.End;

    public IEnumerable<TaskItem> Today()
    {
        var end = Now().Date.AddDays(1);
        return Db.Tasks.Where(t => !IsFinished(t) && When(t) is { } w && w < end).OrderBy(t => When(t));
    }

    public IEnumerable<TaskItem> Upcoming(int days = 7)
    {
        var from = Now().Date.AddDays(1); var to = from.AddDays(days);
        return Db.Tasks.Where(t => !IsFinished(t) && When(t) is { } w && w >= from && w < to).OrderBy(t => When(t));
    }

    public IEnumerable<TaskItem> WithAlarm() =>
        Db.Tasks.Where(t => !IsFinished(t) && AlarmTime(t) is { } a && t.AlarmRangFor != a).OrderBy(t => AlarmTime(t));

    public IEnumerable<TaskItem> Search(string q)
    {
        q = q.Trim();
        if (q.Length == 0) return Enumerable.Empty<TaskItem>();
        if (Find(q) is { } exact) return new[] { exact };
        return Db.Tasks.Where(t => t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                   Key(t).Equals(q, StringComparison.OrdinalIgnoreCase) ||
                                   t.Notes.Any(b => b.Text.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(t => IsFinished(t)).ThenBy(t => t.Title).Take(100);
    }

    // ---------- alarms ----------

    public static DateTime? AlarmTime(TaskItem t) => t.Alarm.Mode switch
    {
        AlarmMode.AtStart => t.Start,
        AlarmMode.Before => t.Start?.AddMinutes(-t.Alarm.Minutes),
        AlarmMode.At => t.Alarm.At,
        _ => null,
    };

    /// <summary>Alarms that should ring now (each once; a snoozed one when its snooze ends).</summary>
    public List<TaskItem> DueAlarms()
    {
        var now = Now();
        var due = new List<TaskItem>();
        foreach (var t in Db.Tasks)
        {
            if (IsFinished(t)) continue;
            if (t.SnoozedUntil is { } s) { if (now >= s) due.Add(t); continue; }
            if (AlarmTime(t) is { } a && now >= a && t.AlarmRangFor != a && now - a < TimeSpan.FromHours(12)) due.Add(t);
        }
        return due;
    }

    public void MarkRang(TaskItem t) { t.AlarmRangFor = AlarmTime(t); t.SnoozedUntil = null; Edited(t); }
    public void Snooze(TaskItem t, int minutes) { t.AlarmRangFor = AlarmTime(t); t.SnoozedUntil = Now().AddMinutes(minutes); Edited(t); }

    // ---------- changes ----------

    public void Edited(TaskItem t) { t.Modified = DateTime.UtcNow; Touch(); }
    public void Edited(Project p) { p.Modified = DateTime.UtcNow; Touch(); }
    public void ListsEdited() { Db.ListsModified = DateTime.UtcNow; Touch(); }

    public Project AddProject(string name, string? key = null, string? color = null)
    {
        name = name.Trim();
        if (name.Length == 0) name = "New project";
        var p = new Project { Name = name, Color = color ?? Palette[Db.Projects.Count % Palette.Length], Order = Db.Projects.Count };
        p.Key = key != null && KeyProblem(key, null) == null ? key.ToUpperInvariant() : MakeKey(name, p.Id);
        Db.Projects.Add(p);
        Edited(p);
        return p;
    }

    public static readonly string[] Palette = { "#7C3AED", "#0EA5E9", "#E11D48", "#16A34A", "#D97706", "#2563EB", "#DB2777", "#0D9488", "#64748B", "#9333EA" };

    public string? KeyProblem(string key, Project? self)
    {
        key = key.Trim();
        if (!Regex.IsMatch(key, "^[A-Za-z][A-Za-z0-9]{1,5}$")) return "Use 2 to 6 letters or digits, starting with a letter.";
        if (Db.Projects.Any(p => p != self && p.Key.Equals(key, StringComparison.OrdinalIgnoreCase))) return "Another project uses this code.";
        return null;
    }

    string MakeKey(string name, string selfId)
    {
        var words = Regex.Matches(name.ToUpperInvariant(), "[A-Z0-9]+").Select(m => m.Value).ToList();
        var basis = words.Count switch
        {
            0 => "PRJ",
            1 => words[0].Length >= 3 ? words[0][..3] : words[0].PadRight(2, 'X'),
            _ => string.Concat(words.Take(3).Select(w => w[0])),
        };
        if (!char.IsLetter(basis[0])) basis = "P" + basis;
        if (basis.Length < 2) basis += "X";
        var key = basis; var n = 2;
        while (Db.Projects.Any(p => p.Id != selfId && p.Key.Equals(key, StringComparison.OrdinalIgnoreCase))) key = basis + n++;
        return key;
    }

    public void DeleteProject(Project p)
    {
        foreach (var t in AllTasks(p).ToList()) Remove(t);
        Db.Projects.Remove(p);
        Db.Deleted[p.Id] = DateTime.UtcNow;
        foreach (var t in Db.Tasks) t.LinkedProjects.Remove(p.Id);
        Touch();
    }

    public TaskItem AddTask(Project p, string title, TaskItem? parent = null, string? sectionId = null)
    {
        var t = new TaskItem
        {
            ProjectId = p.Id, Number = p.NextNumber++, Title = title.Trim(), ParentId = parent?.Id,
            SectionId = parent == null ? sectionId : null, StatusId = FirstStatus.Id,
            Order = (parent == null ? TopTasks(p) : Children(parent)).Select(x => x.Order + 1).DefaultIfEmpty(0).Max(),
        };
        if (t.Title.Length == 0) t.Title = "New task";
        if (parent != null) t.CategoryId = parent.CategoryId;
        Db.Tasks.Add(t);
        p.Modified = DateTime.UtcNow;
        Edited(t);
        return t;
    }

    /// <summary>Removes a task and all its subtasks.</summary>
    public void Remove(TaskItem t)
    {
        foreach (var c in Children(t).ToList()) Remove(c);
        foreach (var k in new[] { "google", "microsoft" })
            if (t.External.TryGetValue(k, out var ev)) Db.Settings.PendingEventDeletes.Add(k + ":" + ev);
        Db.Tasks.Remove(t);
        Db.Deleted[t.Id] = DateTime.UtcNow;
        Touch();
    }

    public void SetStatus(TaskItem t, StatusDef s)
    {
        var wasDone = IsFinished(t);
        t.StatusId = s.Id;
        if (s.Finished && !wasDone) t.FinishedAt = DateTime.UtcNow;
        if (!s.Finished) t.FinishedAt = null;
        if (s.Finished) t.SnoozedUntil = null;
        Edited(t);
    }

    public void ToggleDone(TaskItem t) => SetStatus(t, IsFinished(t) ? FirstStatus : DoneStatus);

    /// <summary>Moves a task (and its subtasks) to another project, section or parent. New ids in the new project.</summary>
    public string? Move(TaskItem t, Project to, string? sectionId, TaskItem? newParent)
    {
        if (newParent != null && (newParent == t || AllDescendants(t).Contains(newParent))) return "A task can't go inside itself.";
        if (newParent != null && newParent.ProjectId != to.Id) return "The new parent is in another project.";
        var moving = new[] { t }.Concat(AllDescendants(t)).ToList();
        if (t.ProjectId != to.Id)
            foreach (var x in moving) { x.ProjectId = to.Id; x.Number = to.NextNumber++; x.Modified = DateTime.UtcNow; }
        t.ParentId = newParent?.Id;
        t.SectionId = newParent == null ? sectionId : null;
        Edited(t);
        return null;
    }

    public void Reorder(TaskItem t, int newIndex)
    {
        var p = Project(t.ProjectId)!;
        var list = (t.ParentId == null ? TopTasks(p).Where(x => x.SectionId == t.SectionId) : Children(Task(t.ParentId)!)).ToList();
        list.Remove(t);
        list.Insert(Math.Clamp(newIndex, 0, list.Count), t);
        for (var i = 0; i < list.Count; i++) list[i].Order = i;
        Edited(t);
    }

    public StatusDef AddStatus(string name, string color)
    {
        var s = new StatusDef { Name = name.Trim(), Color = color };
        Db.Statuses.Insert(Math.Max(0, Db.Statuses.FindLastIndex(x => !x.Finished) + 1), s);
        ListsEdited();
        return s;
    }

    public string? DeleteStatus(StatusDef s)
    {
        if (Db.Statuses.Count <= 2) return "Keep at least two statuses.";
        if (s.Finished && Db.Statuses.Count(x => x.Finished) == 1) return "One status must count as finished.";
        Db.Statuses.Remove(s);
        var to = s.Finished ? DoneStatus : FirstStatus;
        foreach (var t in Db.Tasks.Where(t => t.StatusId == s.Id)) { t.StatusId = to.Id; t.Modified = DateTime.UtcNow; }
        ListsEdited();
        return null;
    }

    public CategoryDef AddCategory(string name, string? color = null)
    {
        var c = new CategoryDef { Name = name.Trim(), Color = color ?? Palette[(Db.Categories.Count + 3) % Palette.Length] };
        Db.Categories.Add(c);
        ListsEdited();
        return c;
    }

    public void DeleteCategory(CategoryDef c)
    {
        Db.Categories.Remove(c);
        foreach (var t in Db.Tasks.Where(t => t.CategoryId == c.Id)) { t.CategoryId = null; t.Modified = DateTime.UtcNow; }
        ListsEdited();
    }

    public void MoveInList<T>(List<T> list, T item, int delta)
    {
        var i = list.IndexOf(item); var j = Math.Clamp(i + delta, 0, list.Count - 1);
        if (i < 0 || i == j) return;
        list.RemoveAt(i); list.Insert(j, item);
        ListsEdited();
    }

    // ---------- text for sharing ----------

    public string ShareText(TaskItem t)
    {
        var sb = new StringBuilder();
        var st = Status(t.StatusId); var cat = Category(t.CategoryId);
        sb.AppendLine($"{(IsFinished(t) ? "✅" : "🔲")} *{t.Title}* ({Key(t)})");
        var loc = PathOf(t); loc = loc[1..loc.LastIndexOf('/')].Replace("/", " › ");
        sb.AppendLine("📁 " + (loc.Length > 0 ? loc : Project(t.ProjectId)?.Name));
        var tags = new List<string>();
        if (st != null) tags.Add("Status: " + st.Name);
        if (cat != null) tags.Add(cat.Name);
        if (t.Priority > 0) tags.Add(new[] { "", "Low", "Medium", "High" }[t.Priority] + " priority");
        sb.AppendLine("🏷 " + string.Join(" · ", tags));
        if (Fmt.Range(t.Start, t.End) is { Length: > 0 } r) sb.AppendLine("🕘 " + r);
        if (AlarmTime(t) is { } a && !IsFinished(t)) sb.AppendLine("⏰ " + Fmt.When(a));
        var kids = Children(t).ToList();
        if (kids.Count > 0)
        {
            sb.AppendLine();
            foreach (var k in kids) sb.AppendLine($"{(IsFinished(k) ? "☑" : "☐")} {k.Title}");
            var (d, n) = Progress(t);
            sb.AppendLine($"Progress: {d} of {n}");
        }
        var text = string.Join("\n\n", t.Notes.Where(b => b.Type == "text" && b.Text.Trim().Length > 0).Select(b => PlainText(b.Text)));
        if (text.Length > 0) { sb.AppendLine(); sb.AppendLine("📝 " + (text.Length > 600 ? text[..600] + "…" : text)); }
        var files = t.Notes.Where(b => b.Type is "file" or "image").Select(b => b.Name).ToList();
        if (files.Count > 0) sb.AppendLine("📎 " + string.Join(", ", files));
        sb.AppendLine();
        sb.Append("Open in Ledge: " + Link(t));
        return sb.ToString();
    }

    /// <summary>Text without markup: links become their paths, **bold** loses its stars.</summary>
    public string PlainText(string stored)
    {
        var s = StoredLinkRx.Replace(stored, m => LinkLabel(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Success ? m.Groups[3].Value : null));
        return s.Replace("**", "");
    }
}

/// <summary>Short, friendly date text.</summary>
public static class Fmt
{
    public static Func<DateTime> Now = () => DateTime.Now;

    public static string Day(DateTime d)
    {
        var today = Now().Date;
        if (d.Date == today) return "Today";
        if (d.Date == today.AddDays(1)) return "Tomorrow";
        if (d.Date == today.AddDays(-1)) return "Yesterday";
        if (d.Date > today && d.Date < today.AddDays(7)) return d.ToString("ddd");
        return d.Year == today.Year ? d.ToString("ddd d MMM") : d.ToString("d MMM yyyy");
    }

    static string Time(DateTime d) => d.ToString("HH:mm");
    static bool HasTime(DateTime d) => d.TimeOfDay != TimeSpan.Zero;

    public static string When(DateTime d) => HasTime(d) ? $"{Day(d)} {Time(d)}" : Day(d);

    public static string Range(DateTime? s, DateTime? e)
    {
        if (s == null && e == null) return "";
        if (s == null) return "Due " + When(e!.Value);
        if (e == null) return When(s.Value);
        if (s.Value.Date == e.Value.Date)
            return HasTime(s.Value) || HasTime(e.Value) ? $"{Day(s.Value)} {Time(s.Value)} – {Time(e.Value)}" : Day(s.Value);
        return $"{When(s.Value)} – {When(e.Value)}";
    }

    public static string Duration(int seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : $"{t.Minutes}m {t.Seconds:00}s";
    }

    public static string AlarmText(TaskItem t) => t.Alarm.Mode switch
    {
        AlarmMode.AtStart => "at start",
        AlarmMode.Before => t.Alarm.Minutes >= 60 && t.Alarm.Minutes % 60 == 0 ? $"{t.Alarm.Minutes / 60} h before" : $"{t.Alarm.Minutes} min before",
        AlarmMode.At => t.Alarm.At is { } a ? When(a) : "",
        _ => "",
    };
}
