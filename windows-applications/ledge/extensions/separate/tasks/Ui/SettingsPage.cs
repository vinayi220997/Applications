using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Material.Icons;

namespace Ledge.Ext.Tasks.Ui;

/// <summary>Settings › Extensions › Tasks (also opens from the gear in the panel).</summary>
public sealed class SettingsPage : UserControl
{
    readonly TasksExtension _x;
    Store S => _x.Store;
    TaskSettings St => S.Db.Settings;
    readonly StackPanel _root = new() { Spacing = 2 };

    public SettingsPage(TasksExtension x)
    {
        _x = x;
        Content = _root;
        Build();
    }

    void Build()
    {
        _root.Children.Clear();
        Section("Statuses", "Where a task is. Drag order = column order on the board. One status counts as finished.", Statuses());
        Section("Categories", "What kind of task it is.", Categories());
        Section("Backup and sync", "", Backup());
        Section("Calendars", "Put timed tasks in your calendar and keep both in step.", Calendars());
        Section("Import", "Bring tasks from other apps. They go into a project you choose.", Import());
        Section("Export", "", K.Row(8, K.Btn("Export or share…", () => ExportWindow.Open(_x, null, this), MaterialIconKind.ExportVariant), K.Dim("Excel, CSV, PDF report, calendar file or Tasks file.")));
        Section("Defaults", "", Defaults());
        Section("Quick symbols", "", Help());
        _root.Children.Add(K.Faint($"Tasks {_x.Ctx.Manifest.Version} · data in {_x.Persist.Folder}", 11));
    }

    void Section(string title, string hint, Control body)
    {
        var head = K.Text(title, 15, true);
        head.Margin = new Thickness(0, 16, 0, 2);
        _root.Children.Add(head);
        if (hint.Length > 0) _root.Children.Add(K.Dim(hint));
        body.Margin = new Thickness(0, 6, 0, 0);
        _root.Children.Add(body);
    }

    Control ColorDot(string color, Action<string> pick)
    {
        var b = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = K.Brush(color), VerticalAlignment = VerticalAlignment.Center };
        K.Clickable(b, () =>
        {
            var m = new ContextMenu();
            foreach (var c in Store.Palette) { var cc = c; var i = new MenuItem { Header = c, Icon = K.Dot(c, 14) }; i.Click += (_, _) => pick(cc); m.Items.Add(i); }
            m.Open(b);
        }, "Pick colour");
        ToolTip.SetTip(b, "Pick colour");
        return b;
    }

    Control Statuses()
    {
        var col = new StackPanel { Spacing = 4 };
        foreach (var st in S.Db.Statuses.ToList())
        {
            var name = K.Field("Status name", st.Name); name.Width = 180;
            name.LostFocus += (_, _) => { var v = (name.Text ?? "").Trim(); if (v.Length > 0 && v != st.Name) { st.Name = v; S.ListsEdited(); } };
            var fin = new CheckBox { Content = "Counts as finished", IsChecked = st.Finished };
            fin.IsCheckedChanged += (_, _) =>
            {
                if (fin.IsChecked != true && S.Db.Statuses.Count(z => z.Finished) == 1 && st.Finished) { fin.IsChecked = true; _x.Ctx.Toast("One status must count as finished."); return; }
                st.Finished = fin.IsChecked == true; S.ListsEdited();
            };
            var work = new RadioButton { Content = "\"Start now\" goes here", IsChecked = S.WorkingStatus == st, GroupName = "working" };
            work.IsCheckedChanged += (_, _) => { if (work.IsChecked == true) { foreach (var z in S.Db.Statuses) z.Working = z == st; S.ListsEdited(); } };
            var row = K.Row(8, K.Icon(MaterialIconKind.DragHorizontalVariant, 14), ColorDot(st.Color, c => { st.Color = c; S.ListsEdited(); Build(); }), name, fin, work,
                K.IconBtn(MaterialIconKind.ArrowUp, "Move up", () => { S.MoveInList(S.Db.Statuses, st, -1); Build(); }, 13),
                K.IconBtn(MaterialIconKind.ArrowDown, "Move down", () => { S.MoveInList(S.Db.Statuses, st, 1); Build(); }, 13),
                K.IconBtn(MaterialIconKind.DeleteOutline, "Delete status", () =>
                {
                    var n = S.Db.Tasks.Count(t => t.StatusId == st.Id);
                    void Del() { if (S.DeleteStatus(st) is { } p) _x.Ctx.Toast(p); Build(); }
                    if (n == 0) Del(); else Dialogs.Confirm(this, "Delete status", $"{n} task{(n == 1 ? "" : "s")} use \"{st.Name}\". They move to \"{(st.Finished ? S.DoneStatus : S.FirstStatus).Name}\".", "Delete", Del);
                }, 13));
            col.Children.Add(row);
        }
        col.Children.Add(K.Link("Add status", () => { S.AddStatus("New status", Store.Palette[(S.Db.Statuses.Count + 4) % Store.Palette.Length]); Build(); }, MaterialIconKind.Plus));
        return col;
    }

    Control Categories()
    {
        var col = new StackPanel { Spacing = 4 };
        foreach (var c in S.Db.Categories.ToList())
        {
            var name = K.Field("Category name", c.Name); name.Width = 180;
            name.LostFocus += (_, _) => { var v = (name.Text ?? "").Trim(); if (v.Length > 0 && v != c.Name) { c.Name = v; S.ListsEdited(); } };
            var n = S.Db.Tasks.Count(t => t.CategoryId == c.Id);
            col.Children.Add(K.Row(8, ColorDot(c.Color, v => { c.Color = v; S.ListsEdited(); Build(); }), name, K.Faint(n + " task" + (n == 1 ? "" : "s")),
                K.IconBtn(MaterialIconKind.ArrowUp, "Move up", () => { S.MoveInList(S.Db.Categories, c, -1); Build(); }, 13),
                K.IconBtn(MaterialIconKind.ArrowDown, "Move down", () => { S.MoveInList(S.Db.Categories, c, 1); Build(); }, 13),
                K.IconBtn(MaterialIconKind.DeleteOutline, "Delete category", () => { S.DeleteCategory(c); Build(); }, 13)));
        }
        col.Children.Add(K.Link("Add category", () => { S.AddCategory("New category"); Build(); }, MaterialIconKind.Plus));
        return col;
    }

    Control Backup()
    {
        var col = new StackPanel { Spacing = 2 };
        col.Children.Add(K.SettingRow("Include Tasks in Ledge backup", "On: your tasks and files go into Ledge's backup (and Google Drive if you use it). Off: they stay only on this PC.",
            K.Switch("Include Tasks in Ledge backup", St.IncludeInBackup, on =>
            {
                try { _x.Persist.SetIncludeInBackup(on, S.Db); St.IncludeInBackup = on; S.Touch(); _x.Save(); _x.Ctx.Toast(on ? "Tasks will be in your Ledge backups." : "Tasks moved out of Ledge backups."); }
                catch (Exception ex) { _x.Ctx.LogError("tasks: move data", ex); _x.Ctx.Toast("Couldn't move the data: " + ex.Message); }
            })));

        // private sync
        var status = K.Faint(St.LastSync is { } ls ? "Last sync " + ls.ToLocalTime().ToString("d MMM HH:mm") : "Not synced yet.");
        var folder = K.Field("Sync folder", St.SyncFolder, @"Like C:\Users\you\Google Drive or OneDrive");
        var pick = K.Btn("Choose…", async () =>
        {
            var p = await _x.Ctx.PickSaveFileAsync("Pick the folder to sync through (Google Drive, OneDrive, USB…)", "Ledge Tasks sync", "Folder", "*.*");
            if (p != null) folder.Text = Path.GetDirectoryName(p);
        });
        var pw = new TextBox { PasswordChar = '●', Watermark = St.SyncPasswordProtected.Length > 0 ? "Password is set (type to change)" : "Sync password (same on every PC)" };
        Avalonia.Automation.AutomationProperties.SetName(pw, "Sync password");
        var syncNow = K.Btn("Sync now", async () => status.Text = await _x.PrivateSyncAsync(quiet: false), MaterialIconKind.Sync);
        var on = K.Switch("Private sync between my PCs", St.SyncOn, v =>
        {
            if (v)
            {
                var f = (folder.Text ?? "").Trim();
                if (!Directory.Exists(f)) { status.Text = "Choose a folder that exists first."; Build(); return; }
                if ((pw.Text ?? "").Length > 0 && (pw.Text ?? "").Length < 8) { status.Text = "Use at least 8 characters for the sync password."; Build(); return; }
                if ((pw.Text ?? "").Length == 0 && St.SyncPasswordProtected.Length == 0) { status.Text = "Type a sync password first."; Build(); return; }
                St.SyncFolder = f;
                if ((pw.Text ?? "").Length > 0) St.SyncPasswordProtected = _x.Ctx.ProtectForUser(pw.Text!);
                St.SyncOn = true; S.Touch();
                _ = _x.PrivateSyncAsync(quiet: false);
            }
            else { St.SyncOn = false; S.Touch(); }
        });
        col.Children.Add(K.SettingRow("Private sync between my PCs", "Encrypted with your own password and kept in a folder you pick. Every 5 minutes and when Ledge starts. Use the same folder and password on each PC.", on));
        var detail = K.Col(6, K.Split(folder, pick), pw, K.Row(8, syncNow, status));
        detail.Margin = new Thickness(12, 0, 0, 6);
        col.Children.Add(detail);

        // lock
        var mins = K.Combo(new[] { 1, 5, 10, 30, 60 }, St.LockMinutes, m => $"after {m} min", m => { St.LockMinutes = m; S.Touch(); }, "Lock again after");
        col.Children.Add(K.SettingRow("Lock Tasks with a password", "Asks for the Password Wallet master password before showing tasks. Needs the Password Wallet extension.",
            K.Row(8, mins, K.Switch("Lock Tasks", St.Locked, v =>
            {
                if (v && _x.Ctx.GetService<Ledge.Sdk.ISecretVault>() == null) { _x.Ctx.Toast("Turn on the Password Wallet extension first."); Build(); return; }
                St.Locked = v; S.Touch(); if (v) _x.LockNow();
            }))));
        return col;
    }

    Control Calendars()
    {
        var col = new StackPanel { Spacing = 8 };
        col.Children.Add(Account(_x.Google, St.Google,
            "Needs a free Google \"OAuth client\" of type Desktop app (Google Cloud Console › APIs & Services › Credentials; turn on the Google Calendar API). Paste its client id and secret here once. Google may say the app is unverified: it's your own, so choose Continue.",
            needsSecret: true));
        col.Children.Add(Account(_x.Microsoft, St.Microsoft,
            "Needs a free app registration (Azure portal › App registrations › New; Accounts in any organizational directory and personal Microsoft accounts; redirect: Mobile and desktop, http://localhost; API permission Calendars.ReadWrite). Paste its Application (client) id here.",
            needsSecret: false));

        // .ics
        var ics = new StackPanel { Spacing = 6 };
        ics.Children.Add(K.Text("Other calendars (Apple, Zoho, work calendars…)", 13.5, true));
        ics.Children.Add(K.Dim("Import a calendar file (.ics) as tasks, export your tasks as one, or add a calendar link (an .ics or webcal:// address) that Tasks checks every 15 minutes."));
        ics.Children.Add(K.Row(8,
            K.Btn("Import .ics file…", () => _ = ImportFile("*.ics"), MaterialIconKind.CalendarImport),
            K.Btn("Export .ics…", () => ExportWindow.Open(_x, null, this), MaterialIconKind.CalendarExport)));
        foreach (var f in St.Feeds.ToList())
            ics.Children.Add(K.Split(K.Col(0, K.Text(f.Name.Length > 0 ? f.Name : f.Url, 12.5, wrap: false), K.Faint($"into {S.Project(f.ProjectId)?.Name ?? "?"} · " + (f.LastError.Length > 0 ? "⚠ " + f.LastError : f.LastFetch is { } lf ? "checked " + lf.ToLocalTime().ToString("HH:mm") : "not checked yet"))),
                K.IconBtn(MaterialIconKind.Close, "Remove calendar link", () => { St.Feeds.Remove(f); S.Touch(); Build(); }, 13)));
        var url = K.Field("Calendar link", "", "https://…/calendar.ics or webcal://…");
        ics.Children.Add(K.Split(url, K.Btn("Add link", () =>
        {
            var u = (url.Text ?? "").Trim();
            if (!(u.StartsWith("http://") || u.StartsWith("https://") || u.StartsWith("webcal://"))) { _x.Ctx.Toast("Paste a link that starts with https:// or webcal://"); return; }
            ChooseProject("Put the events in", "Calendar", p => { St.Feeds.Add(new IcsFeed { Url = u, ProjectId = p.Id, Name = Uri.TryCreate(u.Replace("webcal://", "https://"), UriKind.Absolute, out var x) ? x.Host : u }); S.Touch(); _ = _x.CalendarsAsync(false); Build(); });
        })));
        col.Children.Add(K.Card(ics, 12));
        col.Children.Add(K.Btn("Sync calendars now", async () => _x.Ctx.Toast(await _x.CalendarsAsync(false), 6), MaterialIconKind.Sync));
        return col;
    }

    Control Account(CalendarProvider p, CalendarAccount a, string guide, bool needsSecret)
    {
        var c = new StackPanel { Spacing = 6 };
        c.Children.Add(K.Split(K.Text(p.Name, 13.5, true), K.Switch("Use " + p.Name, a.On, v => { a.On = v; S.Touch(); if (v && p.SignedIn) _ = _x.CalendarsAsync(false); })));
        if (p.SignedIn)
        {
            c.Children.Add(K.Dim("Signed in" + (a.Account.Length > 0 ? " as " + a.Account : "") + (a.LastSync is { } ls ? " · last sync " + ls.ToLocalTime().ToString("d MMM HH:mm") : "") + (a.LastError.Length > 0 ? " · ⚠ " + a.LastError : "")));
            var projects = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 };
            projects.Children.Add(K.Dim("Projects:"));
            var all = new CheckBox { Content = "All", IsChecked = a.Projects.Count == 0 };
            all.IsCheckedChanged += (_, _) => { if (all.IsChecked == true) { a.Projects.Clear(); S.Touch(); Build(); } };
            projects.Children.Add(all);
            foreach (var pr in S.Projects)
            {
                var cb = new CheckBox { Content = pr.Name, IsChecked = a.Projects.Contains(pr.Id) };
                var prc = pr;
                cb.IsCheckedChanged += (_, _) => { if (cb.IsChecked == true) { if (!a.Projects.Contains(prc.Id)) a.Projects.Add(prc.Id); } else a.Projects.Remove(prc.Id); S.Touch(); Build(); };
                projects.Children.Add(cb);
            }
            c.Children.Add(projects);
            var imp = K.Switch("Bring calendar events in as tasks", a.ImportEvents, v =>
            {
                if (v && S.Project(a.ImportProjectId) == null) { ChooseProject("Put calendar events in", "Calendar", pr => { a.ImportProjectId = pr.Id; a.ImportEvents = true; S.Touch(); Build(); }); return; }
                a.ImportEvents = v; S.Touch();
            });
            c.Children.Add(K.SettingRow("Bring calendar events in as tasks", a.ImportEvents && S.Project(a.ImportProjectId) is { } ip ? "Into " + ip.Name + " (next 60 days)" : "Next 60 days, into a project you choose", imp));
            c.Children.Add(K.Row(8,
                K.Btn("Sync now", async () => _x.Ctx.Toast(await _x.CalendarsAsync(false), 6), MaterialIconKind.Sync),
                K.Btn("Sign out", () => { p.RefreshToken = ""; a.Account = ""; a.On = false; _x.SaveAccount(p, a); Build(); }, MaterialIconKind.Logout)));
        }
        else
        {
            c.Children.Add(K.Dim(guide));
            var id = K.Field("Client id", p.ClientId, "Client id");
            var secret = new TextBox { Text = p.ClientSecret, PasswordChar = '●', Watermark = "Client secret" , IsVisible = needsSecret };
            Avalonia.Automation.AutomationProperties.SetName(secret, "Client secret");
            var msg = K.Faint("");
            var sign = K.Btn("Sign in", async () =>
            {
                p.ClientId = (id.Text ?? "").Trim(); p.ClientSecret = (secret.Text ?? "").Trim();
                msg.Text = "Finish signing in in your browser…";
                try
                {
                    a.Account = await p.SignInAsync(_x.Ctx.Open, CancellationToken.None);
                    a.On = true; _x.SaveAccount(p, a);
                    _x.Ctx.Toast("Connected to " + p.Name + ".");
                    _ = _x.CalendarsAsync(false);
                    Build();
                }
                catch (Exception ex) { msg.Text = "⚠ " + ex.Message; _x.SaveAccount(p, a); }
            }, MaterialIconKind.Login, accent: true);
            c.Children.Add(id);
            if (needsSecret) c.Children.Add(secret);
            c.Children.Add(K.Row(8, sign, msg));
        }
        return K.Card(c, 12);
    }

    Control Import()
    {
        var col = new StackPanel { Spacing = 6 };
        col.Children.Add(K.SettingRow("From a file", "Excel or CSV (also Todoist, TickTick, Microsoft Planner/To Do exports saved as CSV), Trello (JSON), Google Tasks (Takeout JSON), calendar (.ics) or a Tasks file.",
            K.Btn("Choose file…", () => _ = ImportFile("*.csv", "*.xlsx", "*.json", "*.ics", "*.ledgetasks", "*.tsv", "*.txt"), MaterialIconKind.FileImportOutline)));
        col.Children.Add(K.SettingRow("From Chrome or Edge", "A bookmarks folder becomes tasks, each with its page link.",
            K.Btn("Choose folder…", ImportBookmarks, MaterialIconKind.BookmarkMultipleOutline)));
        col.Children.Add(K.Dim("Tip: anything in Ledge can become a task. With the Ledge browser companion, use \"Add as a task\" on a page."));
        return col;
    }

    async Task ImportFile(params string[] patterns)
    {
        var path = await _x.Ctx.PickFileAsync("Import tasks", "Tasks, Excel, CSV, JSON, calendar", patterns);
        if (path == null) return;
        try
        {
            if (path.EndsWith(".ledgetasks", StringComparison.OrdinalIgnoreCase))
            {
                var (p, n) = Exporter.Unpack(S, _x.Persist, File.ReadAllBytes(path), null);
                _x.Ctx.Toast($"Imported {n} task{(n == 1 ? "" : "s")} into {p.Name}.");
                return;
            }
            var rows = Importer.Read(path);
            if (rows.Count == 0) { _x.Ctx.Toast("No tasks were found in that file."); return; }
            ChooseProject($"Import {rows.Count} task{(rows.Count == 1 ? "" : "s")} into", Path.GetFileNameWithoutExtension(path), p =>
            {
                var n = Importer.AddRows(S, p, rows);
                _x.Ctx.Toast($"Imported {n} task{(n == 1 ? "" : "s")} into {p.Name}.");
            });
        }
        catch (InvalidDataException ex) { _x.Ctx.Toast(ex.Message, 6); }
        catch (Exception ex) { _x.Ctx.LogError("tasks: import", ex); _x.Ctx.Toast("Import failed: " + ex.Message, 6); }
    }

    void ImportBookmarks()
    {
        var folders = new List<Importer.BookmarkFolder>();
        foreach (var (browser, file) in Importer.BookmarkFiles())
            try { folders.AddRange(Importer.ReadBookmarks(browser, File.ReadAllText(file))); } catch { }
        if (folders.Count == 0) { _x.Ctx.Toast("No Chrome or Edge bookmarks were found on this PC."); return; }
        var m = new ContextMenu();
        foreach (var f in folders.Take(80))
        {
            var ff = f;
            var i = new MenuItem { Header = $"{f.Browser}: {f.Path}  ({f.Links.Count})", Icon = K.Icon(MaterialIconKind.FolderOutline) };
            i.Click += (_, _) => ChooseProject($"Add {ff.Links.Count} pages as tasks to", ff.Path.Split('/').Last(), p =>
            {
                var n = Importer.AddRows(S, p, ff.Links.Select(l => new ImportRow { Title = l.Title.Length > 0 ? l.Title : l.Url, Url = l.Url }));
                _x.Ctx.Toast($"Added {n} task{(n == 1 ? "" : "s")} to {p.Name}.");
            });
            m.Items.Add(i);
        }
        m.Open(this);
    }

    /// <summary>Asks which project (or a new one) something goes into.</summary>
    void ChooseProject(string title, string newName, Action<Project> done)
    {
        Window? w = null;
        Project? chosen = null;
        var name = K.Field("New project name", newName);
        var combo = K.Combo(new Project?[] { null }.Concat(S.Projects).ToList(), null, p => p == null ? "A new project:" : p.Name, p => { chosen = p; name.IsEnabled = p == null; }, "Project");
        combo.SelectedIndex = 0;
        var buttons = K.Row(8, K.Btn("Cancel", () => w!.Close()), K.Btn("OK", () =>
        {
            w!.Close();
            done(chosen ?? S.AddProject((name.Text ?? "").Trim().Length > 0 ? name.Text!.Trim() : newName));
        }, accent: true));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        w = new Window { Title = title, Width = 420, SizeToContent = SizeToContent.Height, CanResize = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var bg = new Border { Padding = new Thickness(18), Child = K.Col(10, K.Text(title, 15, true), combo, name, buttons) };
        K.Res(bg, Border.BackgroundProperty, "LedgeSolidBackground");
        w.Content = bg;
        w.Show();
    }

    Control Defaults()
    {
        var col = new StackPanel { Spacing = 2 };
        var alarms = new[] { -1, 0, 5, 10, 15, 30, 60 };
        col.Children.Add(K.SettingRow("Default alarm", "For new tasks that have a start time.",
            K.Combo(alarms, St.DefaultAlarmMinutes, m => m < 0 ? "None" : m == 0 ? "At start" : $"{m} min before", m => { St.DefaultAlarmMinutes = m; S.Touch(); }, "Default alarm")));
        var days = new[] { 0, 1, 3, 7, 14, 30 };
        col.Children.Add(K.SettingRow("Hide finished tasks after", "They stay searchable and in exports.",
            K.Combo(days, St.HideFinishedAfterDays, d => d == 0 ? "Never" : d == 1 ? "1 day" : $"{d} days", d => { St.HideFinishedAfterDays = d; S.Touch(); }, "Hide finished after")));
        var week = new[] { DayOfWeek.Monday, DayOfWeek.Sunday, DayOfWeek.Saturday };
        col.Children.Add(K.SettingRow("Week starts on", "", K.Combo(week, St.WeekStart, d => d.ToString(), d => { St.WeekStart = d; S.Touch(); }, "Week starts on")));
        var sounds = new[] { "chime", "soft", "bell", "none" };
        col.Children.Add(K.SettingRow("Alarm sound", "", K.Row(6,
            K.Combo(sounds, St.Sound, s => s switch { "chime" => "Chime", "soft" => "Soft", "bell" => "Bell", _ => "No sound" }, s => { St.Sound = s; S.Touch(); }, "Alarm sound"),
            K.IconBtn(MaterialIconKind.Play, "Play", () => TasksExtension.PlaySound(St.Sound)))));
        var mbs = new[] { 5, 10, 20, 50, 100 };
        col.Children.Add(K.SettingRow("Keep a copy of files up to", "Bigger files are linked where they are on the PC.",
            K.Combo(mbs, St.CopyFilesUnderMb, m => $"{m} MB", m => { St.CopyFilesUnderMb = m; S.Touch(); }, "Copy files up to")));
        return col;
    }

    static Control Help()
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("40,*"), RowSpacing = 4 };
        var rows = new[]
        {
            ("/", "Link a project, section, task or subtask. Type / again to go deeper. In the add box it also picks where the task goes."),
            ("#", "Category: #Work"),
            ("@", "Date and time: @today, @tomorrow 3pm, @fri 10-13, @12 dec 15:00"),
            ("!", "Priority: !high, !med, !low"),
            ("~", "Alarm: ~15m (before the start), ~1h, ~0 (at start), ~9:30"),
            ("+", "Status: +review"),
            (">", "Make it a subtask of: >WEB-12"),
        };
        for (var i = 0; i < rows.Length; i++)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var sym = K.Mono(rows[i].Item1, 15); sym.FontWeight = FontWeight.Bold;
            K.Res(sym, TextBlock.ForegroundProperty, "LedgeAccent");
            var txt = K.Dim(rows[i].Item2, 12.5);
            Grid.SetRow(sym, i); Grid.SetRow(txt, i); Grid.SetColumn(txt, 1);
            g.Children.Add(sym); g.Children.Add(txt);
        }
        return K.Col(6, g, K.Faint("Example: Fix menu >WEB-12 #Work @fri 3pm ~15m !high"));
    }
}
