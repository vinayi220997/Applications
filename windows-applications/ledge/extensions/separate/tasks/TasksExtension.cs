using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Ledge.Ext.Tasks.Ui;
using Ledge.Sdk;

namespace Ledge.Ext.Tasks;

/// <summary>Ledge creates this class (named in extension.json) and calls Start when Tasks is turned on.</summary>
public sealed class TasksExtension : ILedgeExtension
{
    public IExtensionContext Ctx { get; private set; } = null!;
    public Store Store { get; private set; } = null!;
    public Persist Persist { get; private set; } = null!;
    public HttpClient Http { get; } = new() { Timeout = TimeSpan.FromSeconds(40) };
    public GoogleCalendar Google { get; private set; } = null!;
    public MicrosoftCalendar Microsoft { get; private set; } = null!;
    public TasksTool Tool { get; private set; } = null!;

    /// <summary>The task the focus timer runs for, and since when.</summary>
    public string? FocusTaskId { get; private set; }
    DateTime _focusFrom;
    DateTime _unlockedUntil = DateTime.MinValue;
    int _ticks;
    bool _syncing, _calSyncing;
    readonly HashSet<string> _ringing = new();
    public event Action? FocusChanged;

    public void Start(IExtensionContext context)
    {
        Ctx = context;
        Persist = new Persist(context.DataFolder);
        var db = Persist.Load(out var problem);
        Store = new Store(db);
        if (problem != null) context.LogError("tasks: " + problem);
        Store.Db.Settings.IncludeInBackup = !Persist.UsePrivate;
        try { Persist.CleanUnusedFiles(Store.Db); } catch { }
        Google = new GoogleCalendar(Http);
        Microsoft = new MicrosoftCalendar(Http);
        LoadAccount(Google, Store.Db.Settings.Google);
        LoadAccount(Microsoft, Store.Db.Settings.Microsoft);

        Tool = new TasksTool(this);
        context.AddTool(Tool);
        context.AddSettingsPage(() => new SettingsPage(this));
        context.Tick += OnTick;
        context.SessionLocked += () => { _unlockedUntil = DateTime.MinValue; Save(); };
        Store.Changed += () => context.RefreshBar();
        RegisterActions();
        context.ServicesChanged += RegisterActions;
        if (Store.Db.Settings.SyncOn) Dispatcher.UIThread.Post(() => _ = PrivateSyncAsync(quiet: true), DispatcherPriority.Background);
    }

    public void Stop()
    {
        StopFocus();
        Save();
        Ctx.Tick -= OnTick;
    }

    void LoadAccount(CalendarProvider p, CalendarAccount a)
    {
        p.ClientId = a.ClientId;
        try { p.ClientSecret = a.ClientSecretProtected.Length > 0 ? Ctx.UnprotectForUser(a.ClientSecretProtected) : ""; } catch { p.ClientSecret = ""; }
        try { p.RefreshToken = a.RefreshTokenProtected.Length > 0 ? Ctx.UnprotectForUser(a.RefreshTokenProtected) : ""; } catch { p.RefreshToken = ""; }
    }

    public void SaveAccount(CalendarProvider p, CalendarAccount a)
    {
        a.ClientId = p.ClientId;
        a.ClientSecretProtected = p.ClientSecret.Length > 0 ? Ctx.ProtectForUser(p.ClientSecret) : "";
        a.RefreshTokenProtected = p.RefreshToken.Length > 0 ? Ctx.ProtectForUser(p.RefreshToken) : "";
        Store.Touch();
    }

    public void Save()
    {
        if (!Store.Dirty) return;
        try { Persist.Save(Store.Db); Store.MarkSaved(); }
        catch (Exception ex) { Ctx.LogError("tasks: save failed", ex); }
    }

    void OnTick()
    {
        _ticks++;
        if (_ticks % 2 == 0) Save();
        CheckAlarms();
        if (FocusTaskId != null) Ctx.RefreshBar();
        if (Store.Db.Settings.SyncOn && _ticks % 300 == 0) _ = PrivateSyncAsync(quiet: true);
        if (_ticks % 900 == 30) _ = CalendarsAsync(quiet: true);
    }

    // ---------- alarms ----------

    void CheckAlarms()
    {
        foreach (var t in Store.DueAlarms())
        {
            if (!_ringing.Add(t.Id)) continue;
            Store.MarkRang(t);
            PlaySound(Store.Db.Settings.Sound);
            var w = new AlarmWindow(this, t);
            w.Closed += (_, _) => _ringing.Remove(t.Id);
            w.Show();
        }
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern bool PlaySound(string? sound, IntPtr mod, uint flags);

    public static void PlaySound(string kind)
    {
        if (!OperatingSystem.IsWindows() || kind == "none") return;
        var alias = kind switch { "bell" => "SystemExclamation", "soft" => "SystemAsterisk", _ => "Notification.Default" };
        try { PlaySound(alias, IntPtr.Zero, 0x00010000 | 0x0001 | 0x0002); } catch { } // SND_ALIAS | SND_ASYNC | SND_NODEFAULT
    }

    // ---------- focus timer ----------

    public bool Focusing(TaskItem t) => FocusTaskId == t.Id;
    public int FocusSecondsNow(TaskItem t) => t.FocusSeconds + (Focusing(t) ? (int)(DateTime.Now - _focusFrom).TotalSeconds : 0);

    public void StartFocus(TaskItem t)
    {
        StopFocus();
        FocusTaskId = t.Id; _focusFrom = DateTime.Now;
        if (!Store.IsFinished(t) && Store.Status(t.StatusId) == Store.FirstStatus) Store.SetStatus(t, Store.WorkingStatus);
        FocusChanged?.Invoke(); Ctx.RefreshBar();
    }

    public void StopFocus()
    {
        if (FocusTaskId == null) return;
        if (Store.Task(FocusTaskId) is { } t) { t.FocusSeconds += (int)(DateTime.Now - _focusFrom).TotalSeconds; Store.Edited(t); }
        FocusTaskId = null;
        FocusChanged?.Invoke(); Ctx.RefreshBar();
    }

    public string? FocusBarText => FocusTaskId != null && Store.Task(FocusTaskId) is { } t ? Fmt.Duration((int)(DateTime.Now - _focusFrom).TotalSeconds) : null;

    // ---------- windows ----------

    readonly Dictionary<string, TaskWindow> _open = new();

    public void OpenTask(TaskItem t)
    {
        if (_open.TryGetValue(t.Id, out var w)) { w.Activate(); return; }
        w = new TaskWindow(this, t);
        _open[t.Id] = w;
        w.Closed += (_, _) => _open.Remove(t.Id);
        w.Show();
    }

    BigWindow? _big;
    public void OpenBig(string view, string? projectId)
    {
        if (_big == null) { _big = new BigWindow(this); _big.Closed += (_, _) => _big = null; _big.Show(); }
        _big.View.Show(view, projectId);
        _big.Activate();
    }

    /// <summary>Opens what a pasted id, link or path points to. False when nothing matches.</summary>
    public bool OpenAny(string text)
    {
        if (Store.Find(text) is { } t) { OpenTask(t); return true; }
        if (Store.FindProject(text) is { } p) { OpenBig("list", p.Id); return true; }
        return false;
    }

    // ---------- lock ----------

    public bool NeedsUnlock => Store.Db.Settings.Locked && DateTime.Now > _unlockedUntil;

    public async Task<bool> UnlockAsync()
    {
        var vault = Ctx.GetService<ISecretVault>();
        if (vault == null) { Ctx.Toast("Turn on the Password Wallet to unlock Tasks."); return false; }
        if (!vault.IsSetUp) { vault.RequestUnlock(); return false; }
        if (!await vault.ConfirmIdentityAsync("Unlock Tasks")) return false;
        _unlockedUntil = DateTime.Now.AddMinutes(Math.Max(1, Store.Db.Settings.LockMinutes));
        return true;
    }

    public void LockNow() { _unlockedUntil = DateTime.MinValue; foreach (var w in _open.Values.ToList()) w.Close(); _big?.Close(); }

    // ---------- sync ----------

    public async Task<string> PrivateSyncAsync(bool quiet)
    {
        var st = Store.Db.Settings;
        if (_syncing) return "A sync is already running.";
        if (!st.SyncOn || st.SyncFolder.Length == 0 || st.SyncPasswordProtected.Length == 0) return "Private sync is off.";
        if (!Directory.Exists(st.SyncFolder)) { var m = "The sync folder isn't there: " + st.SyncFolder; if (!quiet) Ctx.Toast(m); return m; }
        _syncing = true;
        try
        {
            Save();
            var pw = Ctx.UnprotectForUser(st.SyncPasswordProtected);
            // the file work runs off the UI thread on a copy; the merge result is applied back on the UI thread
            var json = System.Text.Json.JsonSerializer.Serialize(Store.Db, Store.Json);
            var (copy, msg) = await Task.Run(() =>
            {
                var s2 = new Store(System.Text.Json.JsonSerializer.Deserialize<TaskDb>(json, Store.Json));
                var r = Sync.Run(s2, Persist, st.SyncFolder, pw);
                return (s2.Db, r);
            });
            Sync.Merge(copy, Store.Db); // edits made while the sync ran
            copy.Settings = Store.Db.Settings;
            copy.Settings.LastSync = DateTime.UtcNow;
            Store.Replace(copy);
            Save();
            if (!quiet) Ctx.Toast(msg);
            return msg;
        }
        catch (Exception ex)
        {
            Ctx.LogError("tasks: private sync", ex);
            var m = "Sync failed: " + ex.Message;
            if (!quiet) Ctx.Toast(m);
            return m;
        }
        finally { _syncing = false; }
    }

    public async Task<string> CalendarsAsync(bool quiet)
    {
        if (_calSyncing) return "";
        _calSyncing = true;
        var report = new List<string>();
        try
        {
            foreach (var (p, a) in new (CalendarProvider, CalendarAccount)[] { (Google, Store.Db.Settings.Google), (Microsoft, Store.Db.Settings.Microsoft) })
            {
                if (!a.On || !p.SignedIn) continue;
                try { report.Add(await CalendarSync.RunAsync(Store, p, a, CancellationToken.None)); SaveAccount(p, a); }
                catch (Exception ex) { a.LastError = ex.Message; report.Add(p.Name + ": " + ex.Message); Ctx.LogError("tasks: calendar " + p.Key, ex); }
            }
            foreach (var f in Store.Db.Settings.Feeds.ToList())
            {
                if (Store.Project(f.ProjectId) is not { } proj) continue;
                try
                {
                    var url = f.Url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase) ? "https://" + f.Url[9..] : f.Url;
                    var text = await Http.GetStringAsync(url);
                    var rows = Ics.Read(text);
                    Importer.AddRows(Store, proj, rows, "ics-feed");
                    f.LastFetch = DateTime.UtcNow; f.LastError = "";
                    report.Add($"{(f.Name.Length > 0 ? f.Name : "Calendar link")}: {rows.Count} events");
                }
                catch (Exception ex) { f.LastError = ex.Message; report.Add("Calendar link: " + ex.Message); }
            }
            Store.Touch();
        }
        finally { _calSyncing = false; }
        var msg = string.Join("\n", report);
        if (!quiet && msg.Length > 0) Ctx.Toast(msg, 6);
        return msg.Length > 0 ? msg : "No calendar is connected.";
    }

    // ---------- other tools ----------

    void RegisterActions()
    {
        if (Ctx.GetService<IActionBus>() is not { } bus) return;
        bus.Register(new LedgeAction("tasks.add", "Add as a task", "text"), i =>
        {
            var text = (i.Text ?? i.PageTitle ?? i.Url ?? "").Trim();
            if (text.Length == 0) return Task.FromResult(ActionResult.Fail("There was nothing to add."));
            var q = QuickAdd.Parse(Store, text.Length > 300 ? text[..300] : text, DateTime.Now);
            var (t, problem) = q.Create(Store, Store.Project(Store.Db.Settings.LastProjectId));
            if (t == null) return Task.FromResult(ActionResult.Fail(problem ?? "Couldn't add it."));
            var link = i.Url ?? i.PageUrl;
            if (!string.IsNullOrEmpty(link)) { t.Notes.Add(new Block { Type = "text", Text = link }); Store.Edited(t); }
            if (i.FilePath is { } fp && File.Exists(fp))
            {
                var img = new[] { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" }.Contains(Path.GetExtension(fp).ToLowerInvariant());
                t.Notes.Add(new Block { Type = img ? "image" : "file", Path = Persist.AddFile(fp), Name = Path.GetFileName(fp), Size = new FileInfo(fp).Length });
                Store.Edited(t);
            }
            return Task.FromResult(ActionResult.Done($"Added {Store.Key(t)} to {Store.Project(t.ProjectId)?.Name}.", Store.Key(t)));
        });
        bus.Register(new LedgeAction("tasks.open", "Open a task by its id or link", "text"), i =>
            Task.FromResult(OpenAny(i.Text ?? i.Url ?? "") ? ActionResult.Done("Opened.") : ActionResult.Fail("No task with that id.")));
    }

    public bool HasReminders => Ctx.GetService<IActionBus>()?.Actions.Any(a => a.Id == "reminder.add") == true;

    public async Task SendToRemindersAsync(TaskItem t)
    {
        var bus = Ctx.GetService<IActionBus>();
        if (bus == null || !HasReminders) { Ctx.Toast("Turn on the Reminders tool (Ledge 3.0 or later) to use this."); return; }
        var at = Store.AlarmTime(t) ?? t.Start ?? DateTime.Now.AddMinutes(15);
        var minutes = Math.Max(1, (int)Math.Ceiling((at - DateTime.Now).TotalMinutes));
        var r = await bus.RunAsync("reminder.add", new ActionInput { Text = $"{t.Title} ({Store.Key(t)})", Extra = new Dictionary<string, string> { ["minutes"] = minutes.ToString() } });
        Ctx.Toast(r.Ok ? r.Message : "Reminders: " + r.Message);
    }
}

public sealed class TasksTool : ExtensionTool
{
    readonly TasksExtension _x;
    public TasksTool(TasksExtension x) { _x = x; }
    public override string Id => "tasks";
    public override string Title => "Tasks";
    public override string Icon => "CheckboxMarkedCircleOutline";
    public override string Description => "Projects, tasks, subtasks, alarms and a board.";
    public override bool IsLive => _x.FocusTaskId != null;
    public override bool Sensitive => _x.Store.Db.Settings.Locked;
    public override string? BarText
    {
        get
        {
            if (_x.FocusBarText is { } f) return f;
            var n = _x.Store.Today().Count();
            return n > 0 ? n.ToString() : null;
        }
    }
    public override Control CreatePanel() => _x.NeedsUnlock ? new LockView(_x, () => _x.Ctx.ShowTool("tasks")) : new TasksView(_x, compact: true);
}
