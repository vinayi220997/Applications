using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Ledge.Ext.Tasks;

/// <summary>One row read from another app, before it becomes a task.</summary>
public sealed class ImportRow
{
    public string Title = "";
    public string Notes = "";
    public string Section = "";
    public string Category = "";
    public string Status = "";
    public bool Done;
    public int Priority;
    public DateTime? Start, End;
    public int Indent;          // 0 = top level, 1 = subtask of the row above with indent 0, …
    public string Url = "";
    public string Uid = "";     // for calendar events: updates the same task on the next import
    public List<string> Checklist = new();
}

public static class Importer
{
    /// <summary>Reads a file by its kind. Throws InvalidDataException with a friendly message when it can't.</summary>
    public static List<ImportRow> Read(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".csv" or ".txt" or ".tsv" => FromTable(Csv.Parse(File.ReadAllText(path), ext == ".tsv" ? '\t' : null)),
            ".xlsx" => FromTable(Xlsx.Read(path)),
            ".json" => FromJson(File.ReadAllText(path)),
            ".ics" => Ics.Read(File.ReadAllText(path)),
            _ => throw new InvalidDataException("Choose a .csv, .xlsx, .json (Trello, Google Tasks) or .ics file."),
        };
    }

    static readonly string[] TitleCols = { "title", "task", "task name", "name", "content", "subject", "summary" };
    static readonly string[] NotesCols = { "notes", "description", "desc", "details", "content details", "note", "body" };
    static readonly string[] StartCols = { "start", "start date", "start time", "begin" };
    static readonly string[] DueCols = { "due", "due date", "date", "end", "end date", "deadline", "due time" };
    static readonly string[] SectionCols = { "section", "list", "list name", "column", "folder name", "bucket" };
    static readonly string[] CategoryCols = { "category", "categories", "tags", "labels", "label", "tag" };
    static readonly string[] StatusCols = { "status", "state", "progress", "completed", "done", "is completed" };
    static readonly string[] PriorityCols = { "priority", "importance" };

    /// <summary>Rows of a table (first row with a title-like column is the header). Knows Todoist and TickTick exports.</summary>
    public static List<ImportRow> FromTable(List<string[]> table)
    {
        var hi = table.FindIndex(r => r.Any(c => TitleCols.Contains(c.Trim().ToLowerInvariant())));
        if (hi < 0) throw new InvalidDataException("The file needs a header row with a column named Title (or Task, Name, Content).");
        var head = table[hi].Select(h => h.Trim().ToLowerInvariant()).ToArray();
        int Col(string[] names) { foreach (var n in names) { var i = Array.IndexOf(head, n); if (i >= 0) return i; } return -1; }
        var todoist = head.Contains("type") && head.Contains("content") && head.Contains("indent");
        var ticktick = head.Contains("kind") && head.Contains("list name");
        int cTitle = Col(TitleCols), cNotes = Col(todoist ? new[] { "description" } : NotesCols), cStart = Col(StartCols), cDue = Col(DueCols),
            cSec = Col(SectionCols), cCat = Col(CategoryCols), cStat = Col(StatusCols), cPri = Col(PriorityCols), cIndent = Col(new[] { "indent", "level" }),
            cType = Col(new[] { "type" }), cUrl = Col(new[] { "url", "link" });
        var rows = new List<ImportRow>();
        var currentSection = "";
        foreach (var r in table.Skip(hi + 1))
        {
            string V(int c) => c >= 0 && c < r.Length ? r[c].Trim() : "";
            if (r.All(string.IsNullOrWhiteSpace)) continue;
            if (todoist)
            {
                var type = V(cType).ToLowerInvariant();
                if (type == "section") { currentSection = V(cTitle); continue; }
                if (type != "task") continue;
            }
            var row = new ImportRow { Title = V(cTitle), Notes = V(cNotes), Section = todoist ? currentSection : V(cSec), Category = V(cCat).Split(',', ';')[0].Trim().TrimStart('@') };
            if (row.Title.Length == 0) continue;
            row.Start = Date(V(cStart)); row.End = Date(V(cDue));
            if (row.Start == null && row.End is { } e && cStart < 0) { row.Start = e; row.End = null; }
            var st = V(cStat);
            row.Status = st;
            row.Done = st.ToLowerInvariant() is "done" or "completed" or "complete" or "true" or "yes" or "x" or "finished" || (ticktick && st is "1" or "2");
            var pri = V(cPri).ToLowerInvariant();
            row.Priority = todoist ? (int.TryParse(pri, out var tp) ? Math.Clamp(tp - 1, 0, 3) : 0)
                : ticktick ? pri switch { "5" => 3, "3" => 2, "1" => 1, _ => 0 }
                : QuickAdd.ParsePriority(pri) ?? (pri.Contains("high") || pri.Contains("urgent") ? 3 : pri.Contains("med") || pri.Contains("normal") ? 2 : pri.Contains("low") ? 1 : 0);
            if (int.TryParse(V(cIndent), out var ind)) row.Indent = Math.Max(0, ind - (todoist ? 1 : 0));
            row.Url = V(cUrl);
            rows.Add(row);
        }
        return rows;
    }

    static readonly string[] DateFormats =
    {
        "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ssK", "yyyy-MM-ddTHH:mm:ss.fffK",
        "yyyy-MM-ddTHH:mm:sszzz", "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yyyy HH:mm", "d/M/yyyy H:mm", "dd-MM-yyyy", "d MMM yyyy", "d MMMM yyyy",
        "MMM d, yyyy", "MMMM d, yyyy", "yyyy/MM/dd", "yyyy/MM/dd HH:mm",
    };

    public static DateTime? Date(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return null;
        if (DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d))
            return s.EndsWith("Z") || Regex.IsMatch(s, @"[+-]\d\d:\d\d$") ? d.ToLocalTime() : d;
        if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var o)) return o.LocalDateTime;
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var oa) && oa > 20000 && oa < 80000) return DateTime.FromOADate(oa);
        var (st, _, used) = QuickAdd.ParseWhen(s.Split(' ', StringSplitOptions.RemoveEmptyEntries), DateTime.Now);
        return used > 0 ? st : null;
    }

    /// <summary>Trello board export or Google Tasks (Takeout) JSON.</summary>
    public static List<ImportRow> FromJson(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); } catch (JsonException) { throw new InvalidDataException("The JSON file can't be read."); }
        var rows = new List<ImportRow>();
        if (root is JsonObject o && o["cards"] is JsonArray cards && o["lists"] is JsonArray lists)
        {
            var listNames = lists.OfType<JsonObject>().ToDictionary(l => (string?)l["id"] ?? "", l => (string?)l["name"] ?? "");
            var checklists = (o["checklists"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
            foreach (var c in cards.OfType<JsonObject>())
            {
                if ((bool?)c["closed"] == true) continue;
                var row = new ImportRow
                {
                    Title = (string?)c["name"] ?? "", Notes = (string?)c["desc"] ?? "",
                    Section = listNames.GetValueOrDefault((string?)c["idList"] ?? "", ""),
                    End = Date((string?)c["due"] ?? ""), Done = (bool?)c["dueComplete"] == true,
                    Category = (c["labels"] as JsonArray)?.OfType<JsonObject>().Select(l => (string?)l["name"]).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? "",
                    Start = Date((string?)c["start"] ?? ""),
                };
                foreach (var cl in checklists.Where(x => (string?)x["idCard"] == (string?)c["id"]))
                    foreach (var it in (cl["checkItems"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
                        row.Checklist.Add(((string?)it["state"] == "complete" ? "[x] " : "[ ] ") + (string?)it["name"]);
                if (row.Title.Length > 0) rows.Add(row);
            }
            return rows;
        }
        if (root is JsonObject g && g["items"] is JsonArray glists)
        {
            foreach (var list in glists.OfType<JsonObject>())
            {
                var section = (string?)list["title"] ?? "";
                var items = (list["items"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
                var byId = items.Where(i => i["id"] != null).ToDictionary(i => (string)i["id"]!, i => i);
                // parents first, then their subtasks right after them
                void Add(JsonObject it, int indent)
                {
                    var row = new ImportRow { Title = (string?)it["title"] ?? "", Notes = (string?)it["notes"] ?? "", Section = section, End = Date((string?)it["due"] ?? ""), Done = (string?)it["status"] == "completed", Indent = indent };
                    if (row.End is { } e && e.TimeOfDay == TimeSpan.Zero) { row.Start = e; row.End = null; }
                    if (row.Title.Length > 0) rows.Add(row);
                    foreach (var child in items.Where(c => (string?)c["parent"] == (string?)it["id"])) Add(child, indent + 1);
                }
                foreach (var it in items.Where(i => i["parent"] == null || !byId.ContainsKey((string?)i["parent"] ?? ""))) Add(it, 0);
            }
            return rows;
        }
        throw new InvalidDataException("This JSON isn't a Trello board export or a Google Tasks (Takeout) file.");
    }

    /// <summary>Adds rows to a project. Sections, categories and statuses are matched by name and made when missing.</summary>
    public static int AddRows(Store store, Project p, IEnumerable<ImportRow> rows, string? feedKey = null)
    {
        var n = 0;
        var parents = new List<TaskItem>();
        foreach (var r in rows)
        {
            TaskItem? existing = null;
            if (r.Uid.Length > 0) existing = store.Db.Tasks.FirstOrDefault(t => t.ProjectId == p.Id && t.External.TryGetValue(feedKey ?? "ics", out var u) && u == r.Uid);
            var parent = r.Indent > 0 && parents.Count >= r.Indent ? parents[r.Indent - 1] : null;
            var sectionId = (string?)null;
            if (parent == null && r.Section.Length > 0)
            {
                var sec = p.Sections.FirstOrDefault(s => s.Name.Equals(r.Section, StringComparison.OrdinalIgnoreCase));
                if (sec == null) { sec = new Section { Name = r.Section }; p.Sections.Add(sec); }
                sectionId = sec.Id;
            }
            var t = existing ?? store.AddTask(p, r.Title, parent, sectionId);
            if (existing != null) { t.Title = r.Title; }
            if (r.Category.Length > 0)
                t.CategoryId = (store.Db.Categories.FirstOrDefault(c => c.Name.Equals(r.Category, StringComparison.OrdinalIgnoreCase)) ?? store.AddCategory(r.Category)).Id;
            var st = r.Status.Length > 0 ? store.Db.Statuses.FirstOrDefault(s => s.Name.Equals(r.Status, StringComparison.OrdinalIgnoreCase)) : null;
            if (st != null) store.SetStatus(t, st);
            else if (r.Done) store.SetStatus(t, store.DoneStatus);
            if (r.Priority > 0) t.Priority = r.Priority;
            t.Start = r.Start; t.End = r.End;
            var text = r.Notes;
            if (r.Url.Length > 0) text = (text.Length > 0 ? text + "\n" : "") + r.Url;
            var tb = t.Notes.FirstOrDefault(b => b.Type == "text");
            if (text.Length > 0) { if (tb == null) t.Notes.Add(new Block { Type = "text", Text = text }); else tb.Text = text; }
            foreach (var c in r.Checklist)
            {
                var sub = store.AddTask(p, c[4..], t);
                if (c.StartsWith("[x]")) store.SetStatus(sub, store.DoneStatus);
            }
            if (r.Uid.Length > 0) t.External[feedKey ?? "ics"] = r.Uid;
            store.Edited(t);
            if (parents.Count > r.Indent) parents.RemoveRange(r.Indent, parents.Count - r.Indent);
            while (parents.Count < r.Indent) parents.Add(parents.LastOrDefault() ?? t);
            parents.Add(t);
            n++;
        }
        return n;
    }

    // ---------- Chrome / Edge bookmarks ----------

    public sealed record BookmarkFolder(string Browser, string Path, List<(string Title, string Url)> Links);

    /// <summary>The bookmarks files of Chrome and Edge profiles on this PC.</summary>
    public static IEnumerable<(string Browser, string File)> BookmarkFiles()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var (name, dir) in new[] { ("Chrome", @"Google\Chrome\User Data"), ("Edge", @"Microsoft\Edge\User Data"), ("Brave", @"BraveSoftware\Brave-Browser\User Data") })
        {
            var root = System.IO.Path.Combine(local, dir);
            if (!Directory.Exists(root)) continue;
            foreach (var prof in Directory.GetDirectories(root))
            {
                var f = System.IO.Path.Combine(prof, "Bookmarks");
                if (File.Exists(f)) yield return (System.IO.Path.GetFileName(prof) == "Default" ? name : $"{name} ({System.IO.Path.GetFileName(prof)})", f);
            }
        }
    }

    /// <summary>Every bookmark folder (with its direct links) in a Chromium bookmarks file.</summary>
    public static List<BookmarkFolder> ReadBookmarks(string browser, string json)
    {
        var res = new List<BookmarkFolder>();
        var root = JsonNode.Parse(json)?["roots"] as JsonObject;
        if (root == null) return res;
        void Walk(JsonObject node, string path)
        {
            var children = (node["children"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
            var links = children.Where(c => (string?)c["type"] == "url").Select(c => ((string?)c["name"] ?? "", (string?)c["url"] ?? "")).ToList();
            if (links.Count > 0) res.Add(new BookmarkFolder(browser, path, links));
            foreach (var c in children.Where(c => (string?)c["type"] == "folder")) Walk(c, path + "/" + (string?)c["name"]);
        }
        foreach (var (key, v) in root)
            if (v is JsonObject o && o["children"] != null) Walk(o, (string?)o["name"] ?? key);
        return res;
    }
}

public static class Exporter
{
    static string Iso(DateTime? d) => d?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "";

    public static readonly string[] Header = { "ID", "Path", "Title", "Project", "Section", "Parent ID", "Status", "Category", "Priority", "Start", "End", "Alarm", "Notes", "Created", "Finished" };

    public static List<string[]> Rows(Store s, IEnumerable<TaskItem> tasks)
    {
        var rows = new List<string[]> { Header };
        foreach (var t in tasks)
        {
            var parent = s.Task(t.ParentId);
            rows.Add(new[]
            {
                s.Key(t), s.PathOf(t), t.Title, s.Project(t.ProjectId)?.Name ?? "", s.Section(s.TopOf(t))?.Name ?? "", parent == null ? "" : s.Key(parent),
                s.Status(t.StatusId)?.Name ?? "", s.Category(t.CategoryId)?.Name ?? "", new[] { "", "Low", "Medium", "High" }[Math.Clamp(t.Priority, 0, 3)],
                Iso(t.Start), Iso(t.End), Fmt.AlarmText(t),
                string.Join("\n", t.Notes.Where(b => b.Type == "text").Select(b => s.PlainText(b.Text))),
                Iso(t.Created.ToLocalTime()), Iso(t.FinishedAt?.ToLocalTime()),
            });
        }
        return rows;
    }

    /// <summary>Tasks in reading order: each project, top tasks, then their subtasks.</summary>
    public static IEnumerable<TaskItem> Ordered(Store s, Project? only = null)
    {
        foreach (var p in only != null ? new[] { only } : s.Projects.ToArray())
            foreach (var t in s.TopTasks(p).OrderBy(t => p.Sections.FindIndex(x => x.Id == t.SectionId)))
            {
                yield return t;
                foreach (var d in s.AllDescendants(t)) yield return d;
            }
    }

    // ---------- .ledgetasks (a project or one task with its subtasks and files) ----------

    public sealed class Package
    {
        public string Format { get; set; } = "ledgetasks/1";
        public Project? Project { get; set; }
        public List<StatusDef> Statuses { get; set; } = new();
        public List<CategoryDef> Categories { get; set; } = new();
        public List<TaskItem> Tasks { get; set; } = new();
        public Dictionary<string, string> Files { get; set; } = new();
    }

    public static byte[] Pack(Store s, Persist persist, Project p, TaskItem? only = null)
    {
        var tasks = only == null ? s.AllTasks(p).ToList() : new[] { only }.Concat(s.AllDescendants(only)).ToList();
        var pkg = new Package { Project = p, Statuses = s.Db.Statuses, Categories = s.Db.Categories, Tasks = tasks };
        long total = 0;
        foreach (var b in tasks.SelectMany(t => t.Notes).Where(b => !b.Linked && b.Path.Length > 0))
        {
            var f = persist.FullPath(b);
            if (!File.Exists(f) || pkg.Files.ContainsKey(b.Path)) continue;
            total += new FileInfo(f).Length;
            if (total > 100L << 20) break;
            pkg.Files[b.Path] = Convert.ToBase64String(File.ReadAllBytes(f));
        }
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, true)) JsonSerializer.Serialize(gz, pkg, Store.Json);
        return ms.ToArray();
    }

    /// <summary>Adds a .ledgetasks package: into <paramref name="into"/>, or as a new project. New ids are given.</summary>
    public static (Project Project, int Count) Unpack(Store s, Persist persist, byte[] data, Project? into)
    {
        Package pkg;
        try
        {
            using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
            pkg = JsonSerializer.Deserialize<Package>(gz, Store.Json) ?? throw new InvalidDataException();
        }
        catch (Exception ex) when (ex is not InvalidDataException) { throw new InvalidDataException("This isn't a Tasks file."); }
        if (!pkg.Format.StartsWith("ledgetasks/")) throw new InvalidDataException("This isn't a Tasks file.");
        var src = pkg.Project ?? new Project { Name = "Imported" };
        var p = into ?? s.AddProject(s.Db.Projects.Any(x => x.Name == src.Name) ? src.Name + " (imported)" : src.Name, null, src.Color);
        var secMap = new Dictionary<string, string>();
        foreach (var sec in src.Sections)
        {
            var mine = p.Sections.FirstOrDefault(x => x.Name.Equals(sec.Name, StringComparison.OrdinalIgnoreCase));
            if (mine == null) { mine = new Section { Name = sec.Name }; p.Sections.Add(mine); }
            secMap[sec.Id] = mine.Id;
        }
        string StatusId(string id)
        {
            var name = pkg.Statuses.FirstOrDefault(x => x.Id == id);
            if (name == null) return s.FirstStatus.Id;
            return (s.Db.Statuses.FirstOrDefault(x => x.Name.Equals(name.Name, StringComparison.OrdinalIgnoreCase)) ?? s.AddStatus(name.Name, name.Color)).Id;
        }
        string? CategoryId(string? id)
        {
            var c = pkg.Categories.FirstOrDefault(x => x.Id == id);
            if (c == null) return null;
            return (s.Db.Categories.FirstOrDefault(x => x.Name.Equals(c.Name, StringComparison.OrdinalIgnoreCase)) ?? s.AddCategory(c.Name, c.Color)).Id;
        }
        var idMap = pkg.Tasks.ToDictionary(t => t.Id, _ => Ids.New());
        var fileMap = new Dictionary<string, string>();
        foreach (var (rel, b64) in pkg.Files)
            fileMap[rel] = persist.AddBytes(Convert.FromBase64String(b64), rel.Length > 13 ? rel[13..] : rel);
        foreach (var t in pkg.Tasks.OrderBy(t => t.Number))
        {
            t.Id = idMap[t.Id];
            t.ProjectId = p.Id;
            t.Number = p.NextNumber++;
            t.ParentId = t.ParentId != null && idMap.TryGetValue(t.ParentId, out var np) ? np : null;
            t.SectionId = t.SectionId != null && secMap.TryGetValue(t.SectionId, out var ns) ? ns : null;
            t.StatusId = StatusId(t.StatusId);
            t.CategoryId = CategoryId(t.CategoryId);
            t.External = new();
            t.Modified = DateTime.UtcNow;
            t.LinkedProjects.Clear();
            foreach (var b in t.Notes)
            {
                b.Id = Ids.New();
                if (!b.Linked && fileMap.TryGetValue(b.Path, out var nf)) b.Path = nf;
                b.Text = Store.StoredLinkRx.Replace(b.Text, m => m.Groups[1].Value == "t" && idMap.TryGetValue(m.Groups[2].Value, out var nid) ? $"[[t:{nid}]]" : m.Groups[1].Value == "t" ? "" : m.Value);
            }
            s.Db.Tasks.Add(t);
        }
        s.Touch();
        return (p, pkg.Tasks.Count);
    }
}

/// <summary>CSV read and write (RFC 4180 quotes; finds , ; or tab by itself).</summary>
public static class Csv
{
    public static List<string[]> Parse(string text, char? sep = null)
    {
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        var firstLine = text.Split('\n')[0];
        var d = sep ?? new[] { ',', ';', '\t' }.OrderByDescending(c => firstLine.Count(x => x == c)).First();
        var rows = new List<string[]>(); var row = new List<string>(); var cell = new StringBuilder(); var q = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (q)
            {
                if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else q = false; }
                else cell.Append(c);
            }
            else if (c == '"') q = true;
            else if (c == d) { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear(); rows.Add(row.ToArray()); row = new();
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row.ToArray()); }
        return rows;
    }

    public static string Write(IEnumerable<string[]> rows)
    {
        var sb = new StringBuilder("\uFEFF");
        foreach (var r in rows)
            sb.Append(string.Join(",", r.Select(c => c.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + c.Replace("\"", "\"\"") + "\"" : c))).Append("\r\n");
        return sb.ToString();
    }
}

/// <summary>The first sheet of an Excel file, read and written without Excel (Open XML by hand).</summary>
public static class Xlsx
{
    static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static List<string[]> Read(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        XDocument Load(string name) { var e = zip.GetEntry(name) ?? throw new InvalidDataException("This Excel file has no " + name + "."); using var s = e.Open(); return XDocument.Load(s); }
        var shared = zip.GetEntry("xl/sharedStrings.xml") != null
            ? Load("xl/sharedStrings.xml").Root!.Elements(M + "si").Select(si => string.Concat(si.Descendants(M + "t").Select(t => t.Value))).ToList()
            : new List<string>();
        // the first sheet in the workbook's order
        var wb = Load("xl/workbook.xml");
        var rid = (string?)wb.Root!.Element(M + "sheets")?.Elements(M + "sheet").FirstOrDefault()?.Attribute(R + "id");
        var sheetPath = "xl/worksheets/sheet1.xml";
        if (rid != null && zip.GetEntry("xl/_rels/workbook.xml.rels") != null)
        {
            var rels = Load("xl/_rels/workbook.xml.rels");
            var target = rels.Root!.Elements().FirstOrDefault(e => (string?)e.Attribute("Id") == rid)?.Attribute("Target")?.Value;
            if (target != null) sheetPath = target.StartsWith("/") ? target[1..] : "xl/" + target;
        }
        var sheet = Load(sheetPath);
        var rows = new List<string[]>();
        foreach (var r in sheet.Descendants(M + "row"))
        {
            var cells = new SortedDictionary<int, string>();
            foreach (var c in r.Elements(M + "c"))
            {
                var col = ColIndex((string?)c.Attribute("r") ?? "A1");
                var t = (string?)c.Attribute("t");
                var v = c.Element(M + "v")?.Value ?? "";
                cells[col] = t switch
                {
                    "s" => int.TryParse(v, out var i) && i < shared.Count ? shared[i] : "",
                    "inlineStr" => string.Concat(c.Descendants(M + "t").Select(x => x.Value)),
                    _ => v,
                };
            }
            if (cells.Count == 0) continue;
            var arr = new string[cells.Keys.Max() + 1];
            for (var i = 0; i < arr.Length; i++) arr[i] = cells.GetValueOrDefault(i, "");
            rows.Add(arr);
        }
        return rows;
    }

    static int ColIndex(string cellRef)
    {
        var n = 0;
        foreach (var ch in cellRef) { if (!char.IsLetter(ch)) break; n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1); }
        return n - 1;
    }

    static string ColName(int i) { var s = ""; i++; while (i > 0) { var m = (i - 1) % 26; s = (char)('A' + m) + s; i = (i - 1) / 26; } return s; }

    public static void Write(string path, List<string[]> rows, string sheetName = "Tasks")
    {
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        void Put(string name, string xml) { using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write(xml); }
        Put("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
        Put("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Put("xl/workbook.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"{WebUtility.HtmlEncode(sheetName)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
        Put("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
        Put("xl/styles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"2\"><xf/><xf fontId=\"1\" applyFont=\"1\"/></cellXfs></styleSheet>");
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        for (var r = 0; r < rows.Count; r++)
        {
            sb.Append($"<row r=\"{r + 1}\">");
            for (var c = 0; c < rows[r].Length; c++)
            {
                var v = rows[r][c] ?? "";
                if (v.Length == 0) continue;
                var clean = new string(v.Where(ch => ch == '\n' || ch == '\t' || ch >= ' ').ToArray());
                sb.Append($"<c r=\"{ColName(c)}{r + 1}\" t=\"inlineStr\"{(r == 0 ? " s=\"1\"" : "")}><is><t xml:space=\"preserve\">{WebUtility.HtmlEncode(clean)}</t></is></c>");
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData></worksheet>");
        Put("xl/worksheets/sheet1.xml", sb.ToString());
    }
}
