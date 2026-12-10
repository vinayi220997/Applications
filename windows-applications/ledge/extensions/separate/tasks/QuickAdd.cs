using System.Globalization;
using System.Text.RegularExpressions;

namespace Ledge.Ext.Tasks;

/// <summary>
/// One-line task entry with symbols:
///   [[WEB]] or [[WEB/Design]]  where the task goes (picked with "/")
///   [[WEB-12]]                 a link to another task, kept in the notes
///   &gt;WEB-12                 make it a subtask of WEB-12
///   #Work      category (made if it doesn't exist)
///   @tomorrow 3pm, @fri 10-13, @12 dec 15:00   date and time (a range sets start and end)
///   !high !med !low (or !3 !2 !1)
///   ~15m ~1h (before the start), ~0 (at start), ~9:30 (at that time)
///   +review    status (first status whose name starts with it)
/// </summary>
public sealed class QuickAdd
{
    public string Title = "";
    public Project? Project;
    public string? SectionId;
    public TaskItem? Parent;
    public string? CategoryName;
    public CategoryDef? Category;
    public StatusDef? Status;
    public int? Priority;
    public DateTime? Start, End;
    public Alarm? Alarm;
    public List<string> Links = new();
    public List<string> Problems = new();

    static readonly Regex LinkRx = new(@"\[\[([^\[\]\n]{1,120})\]\]", RegexOptions.Compiled);

    public static QuickAdd Parse(Store store, string text, DateTime now)
    {
        var q = new QuickAdd();
        text = LinkRx.Replace(text, m =>
        {
            var inner = m.Groups[1].Value.Trim();
            if (store.Find(inner) is { } t) { q.Links.Add(t.Id); return " "; }
            var slash = inner.IndexOf('/');
            if (slash > 0 && store.FindProject(inner[..slash]) is { } pr)
            {
                q.Project = pr;
                q.SectionId = pr.Sections.FirstOrDefault(s => s.Name.Equals(inner[(slash + 1)..].Trim(), StringComparison.OrdinalIgnoreCase))?.Id;
                return " ";
            }
            if (store.FindProject(inner) is { } p) { q.Project = p; return " "; }
            return m.Value;
        });

        var words = Regex.Split(text.Trim(), @"\s+").Where(w => w.Length > 0).ToList();
        var title = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i];
            if (w.Length > 1 && w[0] == '#')
            {
                var name = w[1..].Replace('_', ' ');
                q.Category = store.Db.Categories.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                          ?? store.Db.Categories.FirstOrDefault(c => c.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
                if (q.Category == null) q.CategoryName = name;
            }
            else if (w.Length > 1 && w[0] == '!' && ParsePriority(w[1..]) is { } pr) q.Priority = pr;
            else if (w.Length > 1 && w[0] == '+')
            {
                var name = w[1..];
                q.Status = store.Db.Statuses.FirstOrDefault(s => s.Name.Replace(" ", "").StartsWith(name, StringComparison.OrdinalIgnoreCase))
                        ?? store.Db.Statuses.FirstOrDefault(s => s.Name.Split(' ').Any(word => word.StartsWith(name, StringComparison.OrdinalIgnoreCase)));
                if (q.Status == null) q.Problems.Add($"No status starts with \"{name}\".");
            }
            else if (w.Length > 1 && w[0] == '>')
            {
                q.Parent = store.Find(w[1..]);
                if (q.Parent == null) q.Problems.Add($"No task {w[1..]}.");
            }
            else if (w.Length > 1 && w[0] == '~' && ParseAlarm(w[1..], now) is { } al) q.Alarm = al;
            else if (w.Length > 1 && w[0] == '@')
            {
                var rest = new List<string> { w[1..] };
                for (var j = i + 1; j < words.Count && j <= i + 3; j++) rest.Add(words[j]);
                var (s, e, used) = ParseWhen(rest, now);
                if (used == 0) { title.Add(w); continue; }
                q.Start = s; q.End = e;
                i += used - 1;
            }
            else title.Add(w);
        }
        q.Title = string.Join(" ", title).Trim();
        if (q.Parent != null) q.Project = store.Project(q.Parent.ProjectId);
        return q;
    }

    public static int? ParsePriority(string s) => s.ToLowerInvariant() switch
    {
        "h" or "high" or "3" or "!" or "urgent" => 3,
        "m" or "med" or "medium" or "2" => 2,
        "l" or "low" or "1" => 1,
        "0" or "none" => 0,
        _ => null,
    };

    public static Alarm? ParseAlarm(string s, DateTime now)
    {
        s = s.ToLowerInvariant();
        if (s is "0" or "start") return new Alarm { Mode = AlarmMode.AtStart };
        var m = Regex.Match(s, @"^(\d{1,4})(m|min|h|hr|d)?$");
        if (m.Success)
        {
            var n = int.Parse(m.Groups[1].Value);
            var mins = m.Groups[2].Value switch { "h" or "hr" => n * 60, "d" => n * 1440, _ => n };
            return mins == 0 ? new Alarm { Mode = AlarmMode.AtStart } : new Alarm { Mode = AlarmMode.Before, Minutes = mins };
        }
        if (ParseTime(s) is { } t)
        {
            var at = now.Date + t;
            if (at <= now) at = at.AddDays(1);
            return new Alarm { Mode = AlarmMode.At, At = at };
        }
        return null;
    }

    static readonly string[] Months = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };

    /// <summary>A date and optional time or time range from the first words. Returns how many words it used (0 = none).</summary>
    public static (DateTime? Start, DateTime? End, int Used) ParseWhen(IList<string> words, DateTime now)
    {
        DateTime? day = null; var used = 0;
        string W(int i) => i < words.Count ? words[i].ToLowerInvariant().TrimEnd(',', '.') : "";

        var w0 = W(0);
        if (w0 is "today" or "tod") { day = now.Date; used = 1; }
        else if (w0 is "tomorrow" or "tmr" or "tom") { day = now.Date.AddDays(1); used = 1; }
        else if (w0 == "next" && W(1) == "week") { day = now.Date.AddDays(7 - ((int)now.DayOfWeek + 6) % 7); used = 2; }
        else if (DayOfWeekOf(w0) is { } dow)
        {
            var add = ((int)dow - (int)now.DayOfWeek + 7) % 7;
            day = now.Date.AddDays(add == 0 ? 7 : add); used = 1;
        }
        else if (DateTime.TryParseExact(w0, new[] { "yyyy-MM-dd", "yyyy-M-d" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)) { day = iso; used = 1; }
        else if (Regex.Match(w0, @"^(\d{1,2})[/.](\d{1,2})(?:[/.](\d{2,4}))?$") is { Success: true } dm)
        {
            var d = int.Parse(dm.Groups[1].Value); var mo = int.Parse(dm.Groups[2].Value);
            var y = dm.Groups[3].Success ? int.Parse(dm.Groups[3].Value) : now.Year;
            if (y < 100) y += 2000;
            if (mo is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, mo))
            {
                day = new DateTime(y, mo, d);
                if (!dm.Groups[3].Success && day < now.Date) day = day.Value.AddYears(1);
                used = 1;
            }
        }
        else if (Regex.Match(w0, @"^(\d{1,2})(st|nd|rd|th)?$") is { Success: true } dn && MonthOf(W(1)) is { } mon)
        {
            day = SafeDate(now, int.Parse(dn.Groups[1].Value), mon); used = day == null ? 0 : 2;
        }
        else if (MonthOf(w0) is { } mon2 && Regex.Match(W(1), @"^(\d{1,2})(st|nd|rd|th)?$") is { Success: true } dn2)
        {
            day = SafeDate(now, int.Parse(dn2.Groups[1].Value), mon2); used = day == null ? 0 : 2;
        }

        // time or range right after the date (or alone: "@3pm" means the next time it's 3pm)
        var ti = used;
        var range = ParseTimeRange(W(ti));
        if (range == null && W(ti + 1) == "-" ) range = ParseTimeRange(W(ti) + "-" + W(ti + 2)) is { } r3 ? r3 : null;
        if (range is { } rg)
        {
            var span = W(ti + 1) == "-" ? 3 : 1;
            var baseDay = day ?? (now.Date + rg.Start > now ? now.Date : now.Date.AddDays(1));
            var s = baseDay + rg.Start;
            DateTime? e = rg.End is { } en ? baseDay + en : null;
            if (e < s) e = e.Value.AddDays(1);
            return (s, e, ti + span);
        }
        return day == null ? (null, null, 0) : (day, null, used);
    }

    static DateTime? SafeDate(DateTime now, int d, int m)
    {
        if (d < 1 || d > DateTime.DaysInMonth(now.Year, m)) return null;
        var r = new DateTime(now.Year, m, d);
        return r < now.Date ? r.AddYears(1) : r;
    }

    static int? MonthOf(string w)
    {
        if (w.Length < 3) return null;
        var i = Array.FindIndex(Months, m => w.StartsWith(m));
        return i < 0 ? null : i + 1;
    }

    static DayOfWeek? DayOfWeekOf(string w)
    {
        if (w.Length < 3) return null;
        foreach (DayOfWeek d in Enum.GetValues(typeof(DayOfWeek)))
            if (d.ToString().ToLowerInvariant().StartsWith(w) && w.Length <= d.ToString().Length) return d;
        return null;
    }

    static (TimeSpan Start, TimeSpan? End)? ParseTimeRange(string w)
    {
        if (w.Length == 0) return null;
        var parts = w.Split('-', 2);
        if (parts.Length == 2)
        {
            var b = ParseTime(parts[1]);
            if (b == null) return null;
            var a = ParseTime(parts[0]);
            // "10-1pm": the first part takes the second's am/pm when that makes sense
            if (a == null && Regex.IsMatch(parts[0], @"^\d{1,2}(:\d{2})?$") && Regex.IsMatch(parts[1], "(am|pm)$"))
                a = ParseTime(parts[0] + parts[1][^2..]);
            if (a == null) return null;
            if (Regex.IsMatch(parts[1], @"^\d{1,2}$") && b < a && b.Value.Hours < 12 && Regex.IsMatch(parts[0], @"^\d{1,2}$")) b = b.Value.Add(TimeSpan.FromHours(12));
            return (a.Value, b);
        }
        return ParseTime(w) is { } t ? (t, null) : null;
    }

    /// <summary>"3pm", "3:30pm", "15:00", "9", "9.30" (a bare number only with am/pm or a colon, except in ranges).</summary>
    public static TimeSpan? ParseTime(string w)
    {
        var m = Regex.Match(w.ToLowerInvariant(), @"^(\d{1,2})(?:[:.](\d{2}))?\s*(am|pm|a|p)?$");
        if (!m.Success) return null;
        var h = int.Parse(m.Groups[1].Value);
        var min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
        var ap = m.Groups[3].Value;
        if (ap.Length == 0 && !m.Groups[2].Success && !w.Contains('-') && h > 24) return null;
        if (ap.StartsWith("p") && h < 12) h += 12;
        if (ap.StartsWith("a") && h == 12) h = 0;
        if (h > 23 || min > 59) return null;
        return new TimeSpan(h, min, 0);
    }

    /// <summary>Creates the task in the store. Returns it, or null with a reason.</summary>
    public (TaskItem? Task, string? Problem) Create(Store store, Project? fallback, string? fallbackSection = null)
    {
        var p = Project ?? fallback ?? store.Projects.FirstOrDefault();
        if (p == null) p = store.AddProject("Inbox", "INB");
        if (Title.Length == 0) return (null, "Write what the task is.");
        var t = store.AddTask(p, Title, Parent, Parent == null ? (Project != null ? SectionId : SectionId ?? fallbackSection) : null);
        if (CategoryName != null) Category = store.AddCategory(CategoryName);
        if (Category != null) t.CategoryId = Category.Id;
        if (Status != null) store.SetStatus(t, Status);
        if (Priority is { } pr) t.Priority = pr;
        t.Start = Start; t.End = End;
        if (Alarm != null) t.Alarm = Alarm;
        else if (Start is { } s && s.TimeOfDay != TimeSpan.Zero && store.Db.Settings.DefaultAlarmMinutes >= 0)
            t.Alarm = store.Db.Settings.DefaultAlarmMinutes == 0 ? new Alarm { Mode = AlarmMode.AtStart } : new Alarm { Mode = AlarmMode.Before, Minutes = store.Db.Settings.DefaultAlarmMinutes };
        if (Links.Count > 0) t.Notes.Add(new Block { Type = "text", Text = string.Join(" ", Links.Select(id => $"[[t:{id}]]")) });
        store.Edited(t);
        return (t, null);
    }
}
