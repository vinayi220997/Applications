using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Ledge.Ext.Tasks;
using Xunit;

namespace Tasks.Tests;

public class QuickAddTests
{
    static readonly DateTime Now = new(2026, 12, 10, 18, 0, 0); // a Thursday

    static (Store S, Project Web) Make()
    {
        var s = new Store();
        var web = s.AddProject("Website launch");
        web.Sections.Add(new Section { Name = "Design" });
        return (s, web);
    }

    [Fact]
    public void Symbols_fill_every_field()
    {
        var (s, web) = Make();
        var parent = s.AddTask(web, "Homepage");
        var q = QuickAdd.Parse(s, $"Fix menu >{s.Key(parent)} #Work @fri 3pm ~15m !high +prog", Now);
        Assert.Equal("Fix menu", q.Title);
        Assert.Same(parent, q.Parent);
        Assert.Equal("Work", q.Category!.Name);
        Assert.Equal(new DateTime(2026, 12, 11, 15, 0, 0), q.Start);
        Assert.Equal(AlarmMode.Before, q.Alarm!.Mode); Assert.Equal(15, q.Alarm.Minutes);
        Assert.Equal(3, q.Priority);
        Assert.Equal("In progress", q.Status!.Name);
        var (t, _) = q.Create(s, null);
        Assert.Equal(parent.Id, t!.ParentId);
        Assert.Equal(web.Id, t.ProjectId);
        Assert.Equal("doing", t.StatusId);
    }

    [Theory]
    [InlineData("@today 9am", 2026, 12, 10, 9, 0, null)]
    [InlineData("@tomorrow 15:30", 2026, 12, 11, 15, 30, null)]
    [InlineData("@fri 10-13", 2026, 12, 11, 10, 0, 13)]
    [InlineData("@12 dec 15:00", 2026, 12, 12, 15, 0, null)]
    [InlineData("@dec 5", 2027, 12, 5, 0, 0, null)]
    [InlineData("@20/12 10am-1pm", 2026, 12, 20, 10, 0, 13)]
    [InlineData("@2027-01-03", 2027, 1, 3, 0, 0, null)]
    [InlineData("@thu", 2026, 12, 17, 0, 0, null)]
    public void Dates(string text, int y, int m, int d, int h, int min, int? endHour)
    {
        var (s, _) = Make();
        var q = QuickAdd.Parse(s, "Task " + text, Now);
        Assert.Equal(new DateTime(y, m, d, h, min, 0), q.Start);
        if (endHour is { } e) Assert.Equal(e, q.End!.Value.Hour); else Assert.Null(q.End);
        Assert.Equal("Task", q.Title);
    }

    [Fact]
    public void Time_alone_means_the_next_time_it_comes()
    {
        var (s, _) = Make();
        Assert.Equal(new DateTime(2026, 12, 11, 9, 0, 0), QuickAdd.Parse(s, "x @9am", Now).Start);
        Assert.Equal(new DateTime(2026, 12, 10, 20, 0, 0), QuickAdd.Parse(s, "x @8pm", Now).Start);
    }

    [Fact]
    public void Words_after_the_date_stay_in_the_title()
    {
        var (s, _) = Make();
        var q = QuickAdd.Parse(s, "Call bank @tomorrow 3pm about the loan", Now);
        Assert.Equal("Call bank about the loan", q.Title);
        Assert.Equal(new DateTime(2026, 12, 11, 15, 0, 0), q.Start);
    }

    [Fact]
    public void Picked_location_and_links()
    {
        var (s, web) = Make();
        var other = s.AddProject("Brand kit", "BRD");
        var linked = s.AddTask(other, "Colours");
        var q = QuickAdd.Parse(s, $"Hero [[{web.Key}/Design]] see [[BRD-1]] #NewCat", Now);
        Assert.Same(web, q.Project);
        Assert.Equal(web.Sections[0].Id, q.SectionId);
        Assert.Equal(linked.Id, q.Links.Single());
        Assert.Equal("NewCat", q.CategoryName);
        var (t, _) = q.Create(s, other);
        Assert.Equal(web.Sections[0].Id, t!.SectionId);
        Assert.Contains($"[[t:{linked.Id}]]", t.Notes.Single().Text);
        Assert.Contains(s.Db.Categories, c => c.Name == "NewCat");
    }

    [Theory]
    [InlineData("~0", AlarmMode.AtStart, 0)]
    [InlineData("~1h", AlarmMode.Before, 60)]
    [InlineData("~2d", AlarmMode.Before, 2880)]
    [InlineData("~9:30", AlarmMode.At, 0)]
    public void Alarms(string w, AlarmMode mode, int minutes)
    {
        var (s, _) = Make();
        var a = QuickAdd.Parse(s, "x " + w, Now).Alarm!;
        Assert.Equal(mode, a.Mode);
        if (mode == AlarmMode.At) Assert.Equal(new DateTime(2026, 12, 11, 9, 30, 0), a.At); else Assert.Equal(minutes, a.Minutes);
    }

    [Fact]
    public void Default_alarm_for_timed_tasks()
    {
        var (s, web) = Make();
        var (t, _) = QuickAdd.Parse(s, "Meet @tomorrow 10am", Now).Create(s, web);
        Assert.Equal(AlarmMode.Before, t!.Alarm.Mode);
        Assert.Equal(15, t.Alarm.Minutes);
        var (t2, _) = QuickAdd.Parse(s, "Pay @tomorrow", Now).Create(s, web);
        Assert.Equal(AlarmMode.None, t2!.Alarm.Mode);
    }
}

public class StoreTests
{
    [Fact]
    public void Keys_ids_links_paths()
    {
        var s = new Store();
        var a = s.AddProject("Website launch");
        var b = s.AddProject("Web shop");
        var c = s.AddProject("Home");
        Assert.Equal("WL", a.Key); Assert.Equal("WS", b.Key); Assert.Equal("HOM", c.Key);
        var t = s.AddTask(a, "Homepage");
        var sub = s.AddTask(a, "Menu", t);
        Assert.Equal("WL-1", s.Key(t)); Assert.Equal("WL-2", s.Key(sub));
        Assert.Same(sub, s.Find("wl-2"));
        Assert.Same(sub, s.Find("ledge://tasks/WL-2"));
        Assert.Same(sub, s.Find("/Website launch/Homepage/Menu"));
        Assert.Null(s.Find("WL-99"));
        Assert.Equal("Another project uses this code.", s.KeyProblem("ws", a));
        Assert.NotNull(s.KeyProblem("1AB", a));
    }

    [Fact]
    public void Links_survive_renames_and_show_backlinks()
    {
        var s = new Store();
        var p = s.AddProject("Website", "WEB");
        var sec = new Section { Name = "Design" }; p.Sections.Add(sec);
        var a = s.AddTask(p, "A"); var b = s.AddTask(p, "B");
        var stored = s.FromEditText("see [[WEB-1]] and [[WEB/Design]] and [[WEB]] and [[nothing]]");
        Assert.Equal($"see [[t:{a.Id}]] and [[s:{p.Id}/{sec.Id}]] and [[p:{p.Id}]] and [[nothing]]", stored);
        b.Notes.Add(new Block { Text = stored });
        p.Key = "SITE"; sec.Name = "Look";
        Assert.Equal("see [[SITE-1]] and [[SITE/Look]] and [[SITE]] and [[nothing]]", s.ToEditText(stored));
        Assert.Same(b, s.LinksTo(a).Single());
        Assert.Contains("/Website/A SITE-1", s.PlainText(stored));
    }

    [Fact]
    public void Remove_takes_subtasks_and_queues_calendar_deletes()
    {
        var s = new Store();
        var p = s.AddProject("P");
        var t = s.AddTask(p, "T"); var c = s.AddTask(p, "C", t); s.AddTask(p, "G", c);
        t.External["google"] = "ev1";
        s.Remove(t);
        Assert.Empty(s.Db.Tasks);
        Assert.Equal(3, s.Db.Deleted.Count);
        Assert.Equal("google:ev1", s.Db.Settings.PendingEventDeletes.Single());
        Assert.Equal(4, p.NextNumber); // numbers are never reused
    }

    [Fact]
    public void Move_to_another_project_gives_new_numbers()
    {
        var s = new Store();
        var a = s.AddProject("A", "AA"); var b = s.AddProject("B", "BB");
        s.AddTask(b, "existing");
        var t = s.AddTask(a, "T"); var c = s.AddTask(a, "C", t);
        Assert.Null(s.Move(t, b, null, null));
        Assert.Equal("BB-2", s.Key(t)); Assert.Equal("BB-3", s.Key(c));
        Assert.Equal(b.Id, c.ProjectId);
        Assert.NotNull(s.Move(t, b, null, c)); // can't go inside itself
    }

    [Fact]
    public void Today_upcoming_alarms_and_snooze()
    {
        var now = new DateTime(2026, 12, 10, 9, 0, 0);
        var s = new Store { Now = () => now };
        var p = s.AddProject("P");
        var t = s.AddTask(p, "Now"); t.Start = now.AddMinutes(20); t.Alarm = new Alarm { Mode = AlarmMode.Before, Minutes = 15 };
        var later = s.AddTask(p, "Later"); later.Start = now.AddDays(3);
        var old = s.AddTask(p, "Overdue"); old.End = now.AddDays(-2);
        Assert.Equal(new[] { old, t }, s.Today().ToArray());
        Assert.Equal(later, s.Upcoming().Single());
        Assert.Empty(s.DueAlarms());
        now = now.AddMinutes(6);
        Assert.Equal(t, s.DueAlarms().Single());
        s.Snooze(t, 10);
        Assert.Empty(s.DueAlarms());
        now = now.AddMinutes(11);
        Assert.Equal(t, s.DueAlarms().Single());
        s.MarkRang(t);
        Assert.Empty(s.DueAlarms());
        s.SetStatus(t, s.DoneStatus);
        Assert.NotNull(t.FinishedAt);
        Assert.Equal(2, s.Today().Count() + s.Upcoming().Count());
    }

    [Fact]
    public void Statuses_keep_one_finished()
    {
        var s = new Store();
        Assert.Equal("One status must count as finished.", s.DeleteStatus(s.DoneStatus));
        var p = s.AddProject("P"); var t = s.AddTask(p, "x");
        s.SetStatus(t, s.Db.Statuses.First(z => z.Id == "review"));
        Assert.Null(s.DeleteStatus(s.Db.Statuses.First(z => z.Id == "review")));
        Assert.Equal(s.FirstStatus.Id, t.StatusId);
    }

    [Fact]
    public void Share_text_reads_well()
    {
        var s = new Store();
        var p = s.AddProject("Website launch", "WEB");
        var t = s.AddTask(p, "Finish homepage design");
        t.CategoryId = "work"; t.Priority = 3;
        s.AddTask(p, "Hero", t); var m = s.AddTask(p, "Menu", t); s.SetStatus(m, s.DoneStatus);
        t.Notes.Add(new Block { Text = "Use the **blue** theme" });
        var txt = s.ShareText(t);
        Assert.Contains("*Finish homepage design* (WEB-1)", txt);
        Assert.Contains("☐ Hero", txt); Assert.Contains("☑ Menu", txt);
        Assert.Contains("Progress: 1 of 2", txt);
        Assert.Contains("Use the blue theme", txt);
        Assert.Contains("ledge://tasks/WEB-1", txt);
        Assert.Contains("High priority", txt);
    }
}

public class SyncAndStorageTests
{
    [Fact]
    public void Encrypt_round_trip_and_wrong_password()
    {
        var data = Encoding.UTF8.GetBytes("hello tasks");
        var enc = Sync.Encrypt(data, "correct horse");
        Assert.Equal(data, Sync.Decrypt(enc, "correct horse"));
        Assert.Throws<InvalidDataException>(() => Sync.Decrypt(enc, "wrong"));
        enc[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => Sync.Decrypt(enc, "correct horse"));
    }

    [Fact]
    public void Two_pcs_sync_through_a_folder()
    {
        var root = Directory.CreateTempSubdirectory("tasksync").FullName;
        var folder = Path.Combine(root, "drive"); Directory.CreateDirectory(folder);
        Persist P(string n) { var d = Path.Combine(root, n, "extension-data", "ledge.tasks"); return new Persist(d); }
        var pa = P("pcA"); var pb = P("pcB");
        var a = new Store(); var b = new Store();
        var proj = a.AddProject("Home", "HOM");
        var t1 = a.AddTask(proj, "Buy milk");
        var file = Path.Combine(root, "pic.png"); File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
        t1.Notes.Add(new Block { Type = "image", Path = pa.AddFile(file), Name = "pic.png" });
        Sync.Run(a, pa, folder, "pw12345678");
        Sync.Run(b, pb, folder, "pw12345678");
        var tb = b.Find("HOM-1")!;
        Assert.Equal("Buy milk", tb.Title);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(pb.FullPath(tb.Notes[0])));
        // both add a task: same number on two PCs → one is renumbered
        a.AddTask(proj, "From A");
        b.AddTask(b.Project(proj.Id)!, "From B");
        Thread.Sleep(20);
        tb.Title = "Buy oat milk"; b.Edited(tb);
        Sync.Run(b, pb, folder, "pw12345678");
        Sync.Run(a, pa, folder, "pw12345678");
        Assert.Equal("Buy oat milk", a.Find("HOM-1")!.Title);
        Assert.Equal(3, a.Db.Tasks.Select(t => t.Number).Distinct().Count());
        // delete on A reaches B
        a.Remove(a.Find("HOM-1")!);
        Sync.Run(a, pa, folder, "pw12345678");
        Sync.Run(b, pb, folder, "pw12345678");
        Assert.DoesNotContain(b.Db.Tasks, t => t.Title == "Buy oat milk");
        Assert.Throws<InvalidDataException>(() => Sync.Run(new Store(), pa, folder, "bad password"));
        Directory.Delete(root, true);
    }

    [Fact]
    public void Backup_switch_moves_data_to_a_folder_backups_skip()
    {
        var root = Directory.CreateTempSubdirectory("taskdata").FullName;
        var dataFolder = Path.Combine(root, "extension-data", "ledge.tasks");
        var p = new Persist(dataFolder);
        var s = new Store();
        var proj = s.AddProject("P");
        var t = s.AddTask(proj, "x");
        var f = Path.Combine(root, "a.txt"); File.WriteAllText(f, "hi");
        t.Notes.Add(new Block { Type = "file", Path = p.AddFile(f), Name = "a.txt" });
        p.Save(s.Db);
        p.SetIncludeInBackup(false, s.Db);
        Assert.Equal(Path.Combine(root, ".ledge-tasks-nobackup"), p.Folder);
        Assert.False(File.Exists(Path.Combine(dataFolder, "tasks.json")));
        Assert.True(File.Exists(p.DbFile));
        Assert.Equal("hi", File.ReadAllText(p.FullPath(t.Notes[0])));
        // a new start finds it
        var p2 = new Persist(dataFolder);
        Assert.True(p2.UsePrivate);
        Assert.Equal("x", p2.Load(out _)!.Tasks.Single().Title);
        // after a Ledge restore the private folder was moved aside: it is brought back
        var aside = Path.Combine(root, "before-restore-20261210-101010"); Directory.CreateDirectory(aside);
        Directory.Move(p2.PrivateFolder, Path.Combine(aside, ".ledge-tasks-nobackup"));
        var p3 = new Persist(dataFolder);
        Assert.Equal("x", p3.Load(out _)!.Tasks.Single().Title);
        p3.SetIncludeInBackup(true, s.Db);
        Assert.True(File.Exists(Path.Combine(dataFolder, "tasks.json")));
        Directory.Delete(root, true);
    }

    [Fact]
    public void Broken_file_falls_back_to_last_good_copy()
    {
        var root = Directory.CreateTempSubdirectory("taskprev").FullName;
        var p = new Persist(Path.Combine(root, "extension-data", "ledge.tasks"));
        var s = new Store(); s.AddProject("One");
        p.Save(s.Db); s.AddProject("Two"); p.Save(s.Db);
        File.WriteAllText(p.DbFile, "{ broken");
        var db = p.Load(out var problem);
        Assert.Single(db!.Projects);
        Assert.NotNull(problem);
        Directory.Delete(root, true);
    }
}

public class ImportExportTests
{
    [Fact]
    public void Csv_round_trip_with_quotes()
    {
        var rows = new List<string[]> { new[] { "Title", "Notes" }, new[] { "A, \"quoted\"", "line1\nline2" } };
        var back = Csv.Parse(Csv.Write(rows));
        Assert.Equal(rows[1], back[1]);
    }

    [Fact]
    public void Generic_csv_import_with_sections_and_subtasks()
    {
        var csv = "Task;Due date;Status;Priority;List;Tags;Level\nPlan;2026-12-20;Done;High;Ideas;Work;0\nStep 1;;;low;Ideas;;1\nStep 2;;;;Ideas;;1\n";
        var rows = Importer.FromTable(Csv.Parse(csv));
        var s = new Store(); var p = s.AddProject("Imp");
        Assert.Equal(3, Importer.AddRows(s, p, rows));
        var plan = s.TopTasks(p).Single();
        Assert.True(s.IsFinished(plan));
        Assert.Equal(3, plan.Priority);
        Assert.Equal("Ideas", s.Section(plan)!.Name);
        Assert.Equal(new DateTime(2026, 12, 20), plan.Start);
        Assert.Equal(2, s.Children(plan).Count());
        Assert.Equal("Work", s.Category(plan.CategoryId)!.Name);
    }

    [Fact]
    public void Todoist_csv()
    {
        var csv = "TYPE,CONTENT,DESCRIPTION,PRIORITY,INDENT,AUTHOR,RESPONSIBLE,DATE,DATE_LANG,TIMEZONE\nsection,Errands,,,,,,,,\ntask,Buy bread,fresh,4,1,,,2026-12-11,en,\ntask,Whole grain,,1,2,,,,en,\n";
        var rows = Importer.FromTable(Csv.Parse(csv));
        Assert.Equal(2, rows.Count);
        Assert.Equal("Errands", rows[0].Section);
        Assert.Equal(3, rows[0].Priority);
        Assert.Equal(1, rows[1].Indent);
    }

    [Fact]
    public void TickTick_csv_skips_its_header_lines()
    {
        var csv = "\"Date: 2026-12-10\"\n\"Version: 7.1\"\n\"Folder Name\",\"List Name\",\"Title\",\"Kind\",\"Tags\",\"Content\",\"Start Date\",\"Due Date\",\"Priority\",\"Status\"\n\"\",\"Inbox\",\"Call mom\",\"TEXT\",\"family\",\"\",\"2026-12-12T10:00:00+0000\",\"\",\"5\",\"0\"\n";
        var rows = Importer.FromTable(Csv.Parse(csv));
        Assert.Equal("Call mom", rows.Single().Title);
        Assert.Equal(3, rows[0].Priority);
        Assert.Equal("Inbox", rows[0].Section);
        Assert.NotNull(rows[0].Start);
    }

    [Fact]
    public void Excel_write_then_read()
    {
        var s = new Store(); var p = s.AddProject("X", "XX");
        var t = s.AddTask(p, "Ünïcode & <tags>"); s.AddTask(p, "child", t);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xlsx");
        Xlsx.Write(path, Exporter.Rows(s, Exporter.Ordered(s)));
        var back = Xlsx.Read(path);
        Assert.Equal("ID", back[0][0]);
        Assert.Equal("Ünïcode & <tags>", back[1][2]);
        Assert.Equal("XX-1", back[2][5]); // parent id of the child
        var rows = Importer.FromTable(back);
        Assert.Equal(2, rows.Count);
        File.Delete(path);
    }

    [Fact]
    public void Trello_and_google_tasks()
    {
        var trello = """{"lists":[{"id":"l1","name":"Doing"}],"cards":[{"id":"c1","name":"Card","desc":"d","idList":"l1","closed":false,"due":"2026-12-24T10:00:00.000Z","labels":[{"name":"Red"}]},{"id":"c2","name":"Old","closed":true,"idList":"l1"}],"checklists":[{"idCard":"c1","checkItems":[{"name":"one","state":"complete"},{"name":"two","state":"incomplete"}]}]}""";
        var rows = Importer.FromJson(trello);
        Assert.Single(rows);
        Assert.Equal("Doing", rows[0].Section); Assert.Equal("Red", rows[0].Category);
        Assert.Equal(2, rows[0].Checklist.Count);
        var s = new Store(); var p = s.AddProject("T");
        Importer.AddRows(s, p, rows);
        Assert.Equal(1, s.Progress(s.TopTasks(p).Single()).Done);

        var google = """{"kind":"tasks#taskLists","items":[{"title":"My Tasks","items":[{"id":"a","title":"Parent","status":"needsAction","due":"2026-12-15T00:00:00.000Z"},{"id":"b","title":"Child","parent":"a","status":"completed"}]}]}""";
        var g = Importer.FromJson(google);
        Assert.Equal(new[] { 0, 1 }, g.Select(r => r.Indent));
        Assert.True(g[1].Done);
        Assert.Throws<InvalidDataException>(() => Importer.FromJson("{\"x\":1}"));
    }

    [Fact]
    public void Ics_write_then_read_and_update_by_uid()
    {
        var s = new Store(); var p = s.AddProject("Cal", "CAL");
        var t = s.AddTask(p, "Meeting, with comma; and semicolon");
        t.Start = new DateTime(2026, 12, 15, 10, 0, 0); t.End = new DateTime(2026, 12, 15, 11, 30, 0);
        t.Alarm = new Alarm { Mode = AlarmMode.Before, Minutes = 10 };
        var allDay = s.AddTask(p, "Holiday"); allDay.Start = new DateTime(2026, 12, 25);
        var ics = Ics.Write(s, s.Db.Tasks);
        Assert.Contains("TRIGGER:-PT10M", ics);
        var rows = Ics.Read(ics);
        Assert.Equal(2, rows.Count);
        Assert.Equal("Meeting, with comma; and semicolon (CAL-1)", rows[0].Title);
        Assert.Equal(t.Start, rows[0].Start); Assert.Equal(t.End, rows[0].End);
        Assert.Equal(new DateTime(2026, 12, 25), rows[1].Start); Assert.Null(rows[1].End);
        var s2 = new Store(); var p2 = s2.AddProject("In");
        Importer.AddRows(s2, p2, rows);
        rows[0].Title = "Moved"; rows[0].Start = rows[0].Start!.Value.AddHours(2);
        Importer.AddRows(s2, p2, rows);
        Assert.Equal(2, s2.Db.Tasks.Count); // same UID → updated, not added
        Assert.Equal("Moved", s2.Db.Tasks[0].Title);
    }

    [Fact]
    public void Bookmarks()
    {
        var json = """{"roots":{"bookmark_bar":{"name":"Bookmarks bar","children":[{"type":"url","name":"A","url":"https://a.com"},{"type":"folder","name":"Read later","children":[{"type":"url","name":"B","url":"https://b.com"}]}]},"other":{"name":"Other","children":[]}}}""";
        var f = Importer.ReadBookmarks("Chrome", json);
        Assert.Equal(2, f.Count);
        Assert.Equal("Bookmarks bar/Read later", f[1].Path);
    }

    [Fact]
    public void Tasks_file_keeps_subtasks_files_and_links()
    {
        var root = Directory.CreateTempSubdirectory("pack").FullName;
        var pa = new Persist(Path.Combine(root, "a", "extension-data", "ledge.tasks"));
        var pb = new Persist(Path.Combine(root, "b", "extension-data", "ledge.tasks"));
        var a = new Store(); var p = a.AddProject("Website", "WEB");
        p.Sections.Add(new Section { Name = "Design" });
        var t = a.AddTask(p, "Home", null, p.Sections[0].Id); var c = a.AddTask(p, "Menu", t);
        var f = Path.Combine(root, "x.pdf"); File.WriteAllText(f, "pdf");
        t.Notes.Add(new Block { Type = "file", Path = pa.AddFile(f), Name = "x.pdf" });
        t.Notes.Add(new Block { Text = $"see [[t:{c.Id}]]" });
        a.SetStatus(c, a.Db.Statuses.First(s => s.Id == "review"));
        var bytes = Exporter.Pack(a, pa, p, t);

        var b = new Store(); b.Db.Statuses.RemoveAll(s => s.Id == "review");
        var (np, n) = Exporter.Unpack(b, pb, bytes, null);
        Assert.Equal(2, n);
        var nt = b.TopTasks(np).Single(); var nc = b.Children(nt).Single();
        Assert.Equal("Design", b.Section(nt)!.Name);
        Assert.Equal("pdf", File.ReadAllText(pb.FullPath(nt.Notes[0])));
        Assert.Equal($"see [[t:{nc.Id}]]", nt.Notes[1].Text);
        Assert.Equal("Waiting review", b.Status(nc.StatusId)!.Name); // status made by name
        Assert.Throws<InvalidDataException>(() => Exporter.Unpack(b, pb, new byte[] { 1, 2, 3 }, null));
        Directory.Delete(root, true);
    }
}

/// <summary>A pretend Google Calendar.</summary>
sealed class FakeGoogle : HttpMessageHandler
{
    public readonly Dictionary<string, JsonObject> Events = new();
    public int Posts, Patches, Deletes;
    int _n;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
    {
        var url = r.RequestUri!.ToString();
        if (url.Contains("/token")) return Json("""{"access_token":"at","expires_in":3600}""");
        var body = r.Content != null ? JsonNode.Parse(await r.Content.ReadAsStringAsync(ct)) as JsonObject : null;
        var m = System.Text.RegularExpressions.Regex.Match(url, "/events(?:/([^?]+))?");
        var id = m.Groups[1].Success ? Uri.UnescapeDataString(m.Groups[1].Value) : null;
        if (r.Method == HttpMethod.Post) { Posts++; id = "ev" + ++_n; body!["id"] = id; body["updated"] = DateTime.UtcNow.ToString("o"); Events[id] = body; return Json(body.ToJsonString()); }
        if (r.Method == HttpMethod.Patch) { Patches++; if (!Events.ContainsKey(id!)) return new HttpResponseMessage(HttpStatusCode.NotFound); foreach (var kv in body!.ToList()) Events[id!][kv.Key] = kv.Value?.DeepClone(); Events[id!]["updated"] = DateTime.UtcNow.ToString("o"); return Json(Events[id!].ToJsonString()); }
        if (r.Method == HttpMethod.Delete) { Deletes++; Events.Remove(id!); return new HttpResponseMessage(HttpStatusCode.NoContent); }
        if (id != null) return Events.TryGetValue(id, out var e) ? Json(e.ToJsonString()) : new HttpResponseMessage(HttpStatusCode.NotFound);
        var items = new JsonArray(Events.Values.Select(e => (JsonNode)e.DeepClone()).ToArray());
        items.Add(new JsonObject { ["id"] = "outside", ["summary"] = "Dentist", ["start"] = new JsonObject { ["dateTime"] = DateTime.Today.AddDays(2).AddHours(9).ToString("yyyy-MM-dd'T'HH:mm:ss") + "+00:00" }, ["end"] = new JsonObject { ["dateTime"] = DateTime.Today.AddDays(2).AddHours(10).ToString("yyyy-MM-dd'T'HH:mm:ss") + "+00:00" }, ["updated"] = DateTime.UtcNow.ToString("o") });
        return Json(new JsonObject { ["items"] = items }.ToJsonString());
    }
    static HttpResponseMessage Json(string s) => new(HttpStatusCode.OK) { Content = new StringContent(s, Encoding.UTF8, "application/json") };
}

public class CalendarTests
{
    [Fact]
    public async Task Google_two_way()
    {
        var fake = new FakeGoogle();
        var g = new GoogleCalendar(new HttpClient(fake)) { ClientId = "id", RefreshToken = "rt" };
        var s = new Store(); var p = s.AddProject("Work", "WRK");
        var acc = s.Db.Settings.Google; acc.On = true;
        var t = s.AddTask(p, "Review"); t.Start = DateTime.Today.AddDays(1).AddHours(14); t.End = t.Start.Value.AddHours(1);
        t.Alarm = new Alarm { Mode = AlarmMode.Before, Minutes = 10 };
        s.AddTask(p, "No date");
        await CalendarSync.RunAsync(s, g, acc, default);
        Assert.Equal(1, fake.Posts);
        var ev = fake.Events[t.External["google"]];
        Assert.Equal("Review", (string?)ev["summary"]);
        Assert.Equal(10, (int?)ev["reminders"]!["overrides"]![0]!["minutes"]);
        // nothing changed: nothing sent
        await CalendarSync.RunAsync(s, g, acc, default);
        Assert.Equal(0, fake.Patches);
        // changed in the task → patched
        Thread.Sleep(10);
        t.Title = "Review v2"; s.Edited(t);
        await CalendarSync.RunAsync(s, g, acc, default);
        Assert.Equal(1, fake.Patches);
        // moved in Google → the task follows
        Thread.Sleep(6000 / 1000);
        var newStart = DateTime.Today.AddDays(3).AddHours(9);
        ev["start"] = new JsonObject { ["dateTime"] = new DateTimeOffset(newStart).ToString("yyyy-MM-dd'T'HH:mm:sszzz") };
        ev["end"] = new JsonObject { ["dateTime"] = new DateTimeOffset(newStart.AddHours(1)).ToString("yyyy-MM-dd'T'HH:mm:sszzz") };
        ev["updated"] = DateTime.UtcNow.AddMinutes(1).ToString("o");
        await CalendarSync.RunAsync(s, g, acc, default);
        Assert.Equal(newStart, t.Start);
        // events come in as tasks when asked
        acc.ImportEvents = true; acc.ImportProjectId = p.Id;
        await CalendarSync.RunAsync(s, g, acc, default);
        Assert.Contains(s.Db.Tasks, x => x.Title == "Dentist" && x.External.ContainsKey("google-in"));
        Assert.Equal(1, fake.Posts); // the imported event isn't sent back
        // deleted in Ledge → deleted in Google
        s.Remove(t);
        await CalendarSync.RunAsync(s, g, acc, default);
        Assert.Equal(1, fake.Deletes);
        Assert.Empty(s.Db.Settings.PendingEventDeletes);
    }
}
