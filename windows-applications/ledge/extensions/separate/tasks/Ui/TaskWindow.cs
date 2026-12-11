using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Material.Icons;

namespace Ledge.Ext.Tasks.Ui;

/// <summary>A task (or subtask) opened full size: details, subtasks, linked projects, notes, id and sharing.</summary>
public sealed class TaskWindow : Window
{
    readonly TasksExtension _x;
    readonly TaskItem _t;
    Store S => _x.Store;
    readonly ContentControl _head = new(), _props = new(), _subs = new(), _side = new();
    readonly TextBox _title;
    readonly NotesEditor _notes;
    bool _queued;
    readonly DispatcherTimer _clock;

    public TaskWindow(TasksExtension x, TaskItem t)
    {
        _x = x; _t = t;
        Title = t.Title + " · Tasks";
        Width = 940; Height = 780; MinWidth = 640; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _title = new TextBox { Text = t.Title, FontSize = 21, FontWeight = FontWeight.Bold, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(2, 4), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(_title, "Task title");
        _title.LostFocus += (_, _) => SaveTitle();
        _title.KeyDown += (_, e) => { if (e.Key == Key.Enter) { SaveTitle(); e.Handled = true; } };
        _notes = new NotesEditor(x, t);

        var left = K.Col(6, _title, _props, K.Label("Subtasks"), _subs, K.Label("Description"), _notes);
        left.Margin = new Thickness(20, 12, 16, 24);
        var leftScroll = new ScrollViewer { Content = left };
        var sideBorder = new Border { Child = new ScrollViewer { Content = _side, Padding = new Thickness(14, 12) }, Width = 270, BorderThickness = new Thickness(1, 0, 0, 0) };
        K.Res(sideBorder, Border.BorderBrushProperty, "LedgeDivider");
        K.Res(sideBorder, Border.BackgroundProperty, "LedgeLayerBackground");
        var body = new DockPanel();
        DockPanel.SetDock(sideBorder, Dock.Right);
        body.Children.Add(sideBorder);
        body.Children.Add(leftScroll);
        var page = new DockPanel();
        DockPanel.SetDock(_head, Dock.Top);
        page.Children.Add(_head);
        page.Children.Add(body);
        var bg = new Border { Child = page };
        K.Res(bg, Border.BackgroundProperty, "LedgeSolidBackground");
        Content = bg;

        Build();
        S.Changed += Queue;
        x.FocusChanged += Queue;
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => { if (_x.Focusing(_t)) BuildSide(); };
        _clock.Start();
        Closed += (_, _) => { SaveTitle(); S.Changed -= Queue; x.FocusChanged -= Queue; _clock.Stop(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape && !(FocusManager?.GetFocusedElement() is TextBox)) Close(); };
    }

    void SaveTitle()
    {
        var v = (_title.Text ?? "").Trim();
        if (v.Length > 0 && v != _t.Title) { _t.Title = v; S.Edited(_t); Title = v + " · Tasks"; }
    }

    void Queue()
    {
        if (_queued) return;
        _queued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _queued = false;
            if (S.Task(_t.Id) == null) { Close(); return; }
            Build();
        }, DispatcherPriority.Background);
    }

    void Build()
    {
        BuildHead(); BuildProps(); BuildSubs(); BuildSide();
        if (!_title.IsFocused && _title.Text != _t.Title) _title.Text = _t.Title;
    }

    // ---------- header: where it is, id, copy, share ----------

    void BuildHead()
    {
        var crumbs = K.Row(4);
        var p = S.Project(_t.ProjectId);
        void Crumb(string text, Action? click)
        {
            if (crumbs.Children.Count > 0) crumbs.Children.Add(K.Faint("›"));
            if (click == null) crumbs.Children.Add(K.Text(text, 12.5, true, wrap: false));
            else crumbs.Children.Add(K.Link(text, click));
        }
        if (p != null) Crumb(p.Name, () => _x.OpenBig("list", p.Id));
        if (S.Section(S.TopOf(_t)) is { } sec) Crumb(sec.Name, null);
        foreach (var a in S.Ancestors(_t).Reverse()) { var aa = a; Crumb(a.Title, () => _x.OpenTask(aa)); }
        Crumb(_t.Title, null);
        var id = K.IdChip(S.Key(_t));
        K.Clickable(id, () => CopyMenu(id), "Copy id or link");
        ToolTip.SetTip(id, "Click to copy the id, link or path");
        var copy = K.Btn("Copy", () => { }, MaterialIconKind.ContentCopy);
        copy.Click += (_, _) => CopyMenu(copy);
        var share = K.Btn("Share", () => { }, MaterialIconKind.ShareVariantOutline);
        share.Click += (_, _) => ShareMenu(share);
        var more = K.IconBtn(MaterialIconKind.DotsHorizontal, "More", () => { });
        more.Click += (_, _) => K.ShowMenu(more,
            ("Move to another project or parent…", MaterialIconKind.FolderMoveOutline, MoveDialog),
            ("Duplicate", MaterialIconKind.ContentDuplicate, Duplicate),
            ("-", MaterialIconKind.Minus, () => { }),
            ("Delete task", MaterialIconKind.DeleteOutline, () =>
            {
                var n = S.AllDescendants(_t).Count();
                Dialogs.Confirm(this, "Delete task", $"Delete \"{_t.Title}\"{(n > 0 ? $" and its {n} subtask{(n == 1 ? "" : "s")}" : "")}?", "Delete", () => { S.Remove(_t); Close(); });
            }));
        var g = K.Split(new ScrollViewer { Content = crumbs, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }, id, copy, share, more);
        g.Margin = new Thickness(16, 8, 10, 8);
        var b = new Border { Child = g, BorderThickness = new Thickness(0, 0, 0, 1) };
        K.Res(b, Border.BorderBrushProperty, "LedgeDivider");
        _head.Content = b;
    }

    void CopyMenu(Control anchor) => K.ShowMenu(anchor,
        ($"Copy ID   {S.Key(_t)}", MaterialIconKind.BookmarkOutline, () => Copy(S.Key(_t), "ID copied. Paste it in another task to link it.")),
        ("Copy Ledge link", MaterialIconKind.LinkVariant, () => Copy(S.Link(_t), "Link copied.")),
        ("Copy path", MaterialIconKind.FolderOutline, () => Copy(S.PathOf(_t), "Path copied.")));

    void Copy(string text, string msg) { _ = _x.Ctx.CopyTextAsync(text); _x.Ctx.Toast(msg); }

    void ShareMenu(Control anchor) => K.ShowMenu(anchor,
        ("Share as text (WhatsApp, mail…)", MaterialIconKind.MessageTextOutline, () => Copy(S.ShareText(_t), "Copied as text. Paste it in WhatsApp, mail or anywhere.")),
        ("Share as picture…", MaterialIconKind.ImageOutline, () => _ = Share.SavePictureAsync(_x, _t, this, pdf: false)),
        ("Share as PDF…", MaterialIconKind.FilePdfBox, () => _ = Share.SavePictureAsync(_x, _t, this, pdf: true)),
        ("Share as Tasks file…", MaterialIconKind.PackageVariantClosed, () => _ = Share.SaveTasksFileAsync(_x, _t)));

    // ---------- details ----------

    void BuildProps()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*"), RowSpacing = 8, ColumnSpacing = 10, Margin = new Thickness(0, 6, 0, 0) };
        var row = 0;
        void Add(string label, Control c)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var l = K.Dim(label); l.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(l, row); grid.Children.Add(l);
            Grid.SetRow(c, row); Grid.SetColumn(c, 1); c.HorizontalAlignment = HorizontalAlignment.Left; grid.Children.Add(c);
            row++;
        }

        // status: one click on a coloured pill
        var statuses = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 };
        foreach (var st in S.Db.Statuses)
        {
            var on = st.Id == _t.StatusId;
            var pill = K.Pill(st.Name, st.Color, small: false);
            if (on) { pill.Background = K.Brush(st.Color); ((TextBlock)pill.Child!).Foreground = Brushes.White; }
            var stc = st;
            K.Clickable(pill, () => S.SetStatus(_t, stc), "Status " + st.Name);
            pill.Cursor = new Cursor(StandardCursorType.Hand);
            statuses.Children.Add(pill);
        }
        Add("Status", statuses);

        var cats = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 };
        foreach (var c in S.Db.Categories)
        {
            var on = c.Id == _t.CategoryId;
            var pill = K.Pill(c.Name, c.Color, small: false);
            if (on) { pill.Background = K.Brush(c.Color); ((TextBlock)pill.Child!).Foreground = Brushes.White; }
            var cc = c;
            K.Clickable(pill, () => { _t.CategoryId = on ? null : cc.Id; S.Edited(_t); }, "Category " + c.Name);
            cats.Children.Add(pill);
        }
        cats.Children.Add(K.Link("New", () => Dialogs.Prompt(this, "New category", "Category name", "", n => { if (n.Trim().Length > 0) { var c = S.AddCategory(n); _t.CategoryId = c.Id; S.Edited(_t); } }), MaterialIconKind.Plus));
        Add("Category", cats);

        Add("Priority", K.Segments(K.PriorityNames, _t.Priority, i => { _t.Priority = i; S.Edited(_t); }));
        Add("Start", When(_t.Start, v => { _t.Start = v; if (_t.End < v) _t.End = null; S.Edited(_t); }));
        Add("End", When(_t.End, v => { _t.End = v; S.Edited(_t); }));
        Add("Alarm", AlarmPicker());

        var p = S.Project(_t.ProjectId)!;
        var where = K.Row(8, K.Row(5, K.Dot(p.Color), K.Text(p.Name, 13)));
        if (_t.ParentId == null)
        {
            var secs = new List<Section?> { null }; secs.AddRange(p.Sections);
            if (p.Sections.Count > 0) where.Children.Add(K.Combo(secs, secs.FirstOrDefault(z => z?.Id == _t.SectionId), z => z?.Name ?? "No section", z => { if (_t.SectionId != z?.Id) { _t.SectionId = z?.Id; S.Edited(_t); } }, "Section"));
        }
        else where.Children.Add(K.Faint("subtask of " + S.Key(S.Task(_t.ParentId)!)));
        where.Children.Add(K.Link("Move…", MoveDialog, MaterialIconKind.FolderMoveOutline));
        Add("Project", where);
        _props.Content = grid;
    }

    /// <summary>A date picker, a time box and a clear button.</summary>
    Control When(DateTime? value, Action<DateTime?> set)
    {
        var date = new CalendarDatePicker { SelectedDate = value?.Date, Watermark = "No date", Width = 150, FirstDayOfWeek = S.Db.Settings.WeekStart };
        AutomationProperties.SetName(date, "Date");
        var time = new TextBox { Text = value is { } v && v.TimeOfDay != TimeSpan.Zero ? v.ToString("HH:mm") : "", Watermark = "time", Width = 80 };
        AutomationProperties.SetName(time, "Time");
        void Apply()
        {
            if (date.SelectedDate is not { } d) { if (value != null) set(null); return; }
            var tt = (time.Text ?? "").Trim();
            var span = tt.Length == 0 ? TimeSpan.Zero : QuickAdd.ParseTime(tt) ?? TimeSpan.Zero;
            var nv = d.Date + span;
            if (nv != value) set(nv);
        }
        date.SelectedDateChanged += (_, _) => { if (date.SelectedDate != null && (time.Text ?? "").Length == 0 && value == null) time.Text = ""; Apply(); };
        time.LostFocus += (_, _) => { if (date.SelectedDate == null && (time.Text ?? "").Trim().Length > 0) date.SelectedDate = DateTime.Today; else Apply(); };
        time.KeyDown += (_, e) => { if (e.Key == Key.Enter) { if (date.SelectedDate == null) date.SelectedDate = DateTime.Today; else Apply(); } };
        var quick = K.Row(2,
            K.Link("Today", () => set(DateTime.Today + (value?.TimeOfDay ?? TimeSpan.Zero))),
            K.Link("Tomorrow", () => set(DateTime.Today.AddDays(1) + (value?.TimeOfDay ?? TimeSpan.Zero))));
        var clear = K.IconBtn(MaterialIconKind.Close, "Clear", () => set(null), 13);
        clear.IsVisible = value != null;
        return K.Row(6, date, time, clear, quick);
    }

    Control AlarmPicker()
    {
        var wrap = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 };
        void Chip(string text, bool on, Action a)
        {
            var b = new Button { Content = text, Padding = new Thickness(10, 3), CornerRadius = new CornerRadius(12), FontSize = 12 };
            if (on) { K.Res(b, Button.BackgroundProperty, "LedgeAccentSoftFill"); K.Res(b, Button.ForegroundProperty, "LedgeAccent"); b.FontWeight = FontWeight.SemiBold; }
            AutomationProperties.SetName(b, "Alarm " + text);
            b.Click += (_, _) => a();
            wrap.Children.Add(b);
        }
        var al = _t.Alarm;
        void Set(AlarmMode m, int min = 0, DateTime? at = null) { _t.Alarm = new Alarm { Mode = m, Minutes = min, At = at }; _t.AlarmRangFor = null; _t.SnoozedUntil = null; S.Edited(_t); }
        Chip("None", al.Mode == AlarmMode.None, () => Set(AlarmMode.None));
        Chip("At start", al.Mode == AlarmMode.AtStart, () => Set(AlarmMode.AtStart));
        foreach (var m in new[] { 5, 15, 30, 60 })
            Chip(m >= 60 ? "1 h before" : $"{m} min before", al.Mode == AlarmMode.Before && al.Minutes == m, () => Set(AlarmMode.Before, m));
        var custom = al.Mode == AlarmMode.At || (al.Mode == AlarmMode.Before && al.Minutes is not (5 or 15 or 30 or 60));
        Chip(custom ? "Custom: " + Fmt.AlarmText(_t) : "Custom…", custom, () => Dialogs.Prompt(this, "Custom alarm", "Like 45m, 2h, 1d (before the start) or 9:30, tomorrow 8am", "", v =>
        {
            v = v.Trim();
            if (QuickAdd.ParseAlarm(v.TrimStart('~'), DateTime.Now) is { } a) { _t.Alarm = a; }
            else if (QuickAdd.ParseWhen(v.Split(' ', StringSplitOptions.RemoveEmptyEntries), DateTime.Now) is { Used: > 0, Start: { } when }) _t.Alarm = new Alarm { Mode = AlarmMode.At, At = when };
            else { _x.Ctx.Toast("That alarm time wasn't understood."); return; }
            _t.AlarmRangFor = null; S.Edited(_t);
        }));
        var col = K.Col(3, wrap);
        if (al.Mode is AlarmMode.AtStart or AlarmMode.Before && _t.Start == null) col.Children.Add(K.Faint("Set a start time so this alarm can ring."));
        else if (Store.AlarmTime(_t) is { } at) col.Children.Add(K.Faint("Rings " + Fmt.When(at) + (at < DateTime.Now && _t.AlarmRangFor == at ? " (rang)" : "")));
        return col;
    }

    // ---------- subtasks ----------

    void BuildSubs()
    {
        var col = new StackPanel { Spacing = 2 };
        var (d, n) = S.Progress(_t);
        if (n > 0)
        {
            var bar = new ProgressBar { Minimum = 0, Maximum = n, Value = d, Height = 4, MinHeight = 4, Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
            col.Children.Add(K.Row(8, bar, K.Faint($"{d} of {n} done")));
        }
        void AddRows(TaskItem parent, int depth)
        {
            foreach (var c in S.Children(parent))
            {
                col.Children.Add(SubRow(c, depth));
                AddRows(c, depth + 1);
            }
        }
        AddRows(_t, 0);
        foreach (var pid in _t.LinkedProjects.ToList())
        {
            if (S.Project(pid) is not { } lp) { _t.LinkedProjects.Remove(pid); continue; }
            var (pd, pn) = S.Progress(lp);
            var row = K.Row(8, K.Icon(MaterialIconKind.ArrowTopRight, 15), K.Dim("Linked project:"), K.Pill("/" + lp.Name, lp.Color, small: false), K.Faint($"{pd} of {pn} done"),
                K.IconBtn(MaterialIconKind.Close, "Remove link", () => { _t.LinkedProjects.Remove(pid); S.Edited(_t); }, 12));
            var b = new Border { Child = row, Padding = new Thickness(6, 4), CornerRadius = new CornerRadius(8) };
            K.Clickable(b, () => _x.OpenBig("list", lp.Id), "Open " + lp.Name);
            col.Children.Add(b);
        }
        var add = K.Field("Add subtask", "", "Add a subtask… (symbols work: @fri 3pm  ~15m  #Work  !high)");
        add.InnerLeftContent = K.Icon(MaterialIconKind.Plus, 15);
        var picker = new LinkPicker(add, S);
        add.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || picker.IsOpen) return;
            var q = QuickAdd.Parse(S, add.Text ?? "", DateTime.Now);
            q.Parent ??= _t; q.Project = S.Project(q.Parent.ProjectId);
            var (nt, prob) = q.Create(S, q.Project);
            if (nt == null) { _x.Ctx.Toast(prob ?? ""); return; }
            add.Text = "";
            e.Handled = true;
            Dispatcher.UIThread.Post(() => (_subs.Content as Control)?.FindDescendantOfTypeTextBox()?.Focus(), DispatcherPriority.Background);
        };
        col.Children.Add(add);
        var linkBtn = K.Link("Link a project", () => { }, MaterialIconKind.ArrowTopRight);
        linkBtn.Click += (_, _) =>
        {
            var m = new ContextMenu();
            foreach (var p in S.Projects.Where(p => p.Id != _t.ProjectId && !_t.LinkedProjects.Contains(p.Id)))
            {
                var pp = p;
                var i = new MenuItem { Header = p.Name, Icon = K.Dot(p.Color) };
                i.Click += (_, _) => { _t.LinkedProjects.Add(pp.Id); S.Edited(_t); };
                m.Items.Add(i);
            }
            if (m.Items.Count == 0) m.Items.Add(new MenuItem { Header = "No other projects", IsEnabled = false });
            m.Open(linkBtn);
        };
        col.Children.Add(K.Row(12, linkBtn, K.Faint("or type / in the notes to link any task")));
        _subs.Content = col;
    }

    Control SubRow(TaskItem c, int depth)
    {
        var done = S.IsFinished(c);
        var tick = new CheckBox { IsChecked = done, VerticalAlignment = VerticalAlignment.Center, MinWidth = 0 };
        AutomationProperties.SetName(tick, (done ? "Not done: " : "Done: ") + c.Title);
        tick.IsCheckedChanged += (_, _) => { if ((tick.IsChecked == true) != S.IsFinished(c)) S.ToggleDone(c); };
        var title = K.Text(c.Title, 13, !done, wrap: false);
        if (done) { title.TextDecorations = TextDecorations.Strikethrough; K.Res(title, TextBlock.ForegroundProperty, "LedgeTextTertiary"); }
        var meta = K.Row(6);
        if (!done && S.Status(c.StatusId) is { } st && st != S.FirstStatus) meta.Children.Add(K.Pill(st.Name, st.Color));
        if (Fmt.Range(c.Start, c.End) is { Length: > 0 } r) meta.Children.Add(K.Faint("🕘 " + r));
        if (Store.AlarmTime(c) != null && !done) meta.Children.Add(K.Faint("⏰ " + Fmt.AlarmText(c)));
        var (d, n) = S.Progress(c);
        if (n > 0) meta.Children.Add(K.Faint($"☑ {d}/{n}"));
        if (c.Notes.Count > 0) meta.Children.Add(K.Icon(MaterialIconKind.NoteTextOutline, 12));
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 8 };
        g.Children.Add(tick);
        Grid.SetColumn(title, 1); g.Children.Add(title);
        Grid.SetColumn(meta, 2); g.Children.Add(meta);
        var id = K.IdChip(S.Key(c)); Grid.SetColumn(id, 3); g.Children.Add(id);
        var b = new Border { Child = g, Padding = new Thickness(6 + depth * 24, 3, 6, 3), CornerRadius = new CornerRadius(8) };
        K.Clickable(b, () => _x.OpenTask(c), "Open " + c.Title);
        b.ContextMenu = TaskMenu.For(_x, c);
        return b;
    }

    // ---------- side ----------

    void BuildSide()
    {
        var col = new StackPanel { Spacing = 4 };
        // focus timer
        col.Children.Add(K.Label("Focus timer"));
        var focusing = _x.Focusing(_t);
        col.Children.Add(K.Text(Fmt.Duration(_x.FocusSecondsNow(_t)) + " spent", 14, true));
        col.Children.Add(K.Btn(focusing ? "Stop" : "Focus on this task", () => { if (_x.Focusing(_t)) _x.StopFocus(); else _x.StartFocus(_t); }, focusing ? MaterialIconKind.Stop : MaterialIconKind.TimerOutline, accent: !focusing));
        if (focusing) col.Children.Add(K.Faint("The bar shows the timer while it runs."));

        col.Children.Add(K.Label("Links to this task"));
        var back = S.LinksTo(_t).ToList();
        if (back.Count == 0) col.Children.Add(K.Faint("No other task links here yet. Paste " + S.Key(_t) + " in another task's notes to link it."));
        foreach (var bt in back)
        {
            var r = new Border { Child = K.Row(6, K.Pill(S.Key(bt), "#16A34A"), K.Text(bt.Title, 12.5, wrap: false)), Padding = new Thickness(4, 3), CornerRadius = new CornerRadius(6) };
            K.Clickable(r, () => _x.OpenTask(bt), "Open " + bt.Title);
            col.Children.Add(r);
        }

        col.Children.Add(K.Label("Other Ledge tools"));
        col.Children.Add(K.Btn("Send to Reminders", () => _ = _x.SendToRemindersAsync(_t), MaterialIconKind.BellPlusOutline, tip: "Adds a Ledge reminder at the alarm (or start) time"));
        var cal = new List<string>();
        if (_t.External.ContainsKey("google")) cal.Add("Google Calendar");
        if (_t.External.ContainsKey("microsoft")) cal.Add("Microsoft calendar");
        col.Children.Add(K.Faint(cal.Count > 0 ? "📅 In " + string.Join(" and ", cal) : (_t.Start ?? _t.End) != null ? "📅 Goes to your calendar when one is connected (Settings › Calendars)." : "📅 Give it a date to put it in your calendar."));

        col.Children.Add(K.Label("Unique link"));
        foreach (var (label, value) in new[] { ("ID", S.Key(_t)), ("Ledge link", S.Link(_t)), ("Path", S.PathOf(_t)) })
        {
            var v = K.Mono(value, 11.5); v.TextWrapping = TextWrapping.Wrap;
            var copyBtn = K.IconBtn(MaterialIconKind.ContentCopy, "Copy " + label, () => Copy(value, label + " copied."), 13);
            col.Children.Add(K.Faint(label, 10.5));
            col.Children.Add(K.Split(v, copyBtn));
        }
        col.Children.Add(K.Faint("Paste the ID or link in Tasks' search, or in any task's notes, to jump here.", 11));

        col.Children.Add(K.Label("History"));
        col.Children.Add(K.Faint("Made " + _t.Created.ToLocalTime().ToString("d MMM yyyy, HH:mm")));
        col.Children.Add(K.Faint("Changed " + _t.Modified.ToLocalTime().ToString("d MMM yyyy, HH:mm")));
        if (_t.FinishedAt is { } f) col.Children.Add(K.Faint("Finished " + f.ToLocalTime().ToString("d MMM yyyy, HH:mm")));
        _side.Content = col;
    }

    // ---------- move / duplicate ----------

    void MoveDialog()
    {
        Window? w = null;
        Project target = S.Project(_t.ProjectId)!;
        string? section = _t.ParentId == null ? _t.SectionId : null;
        TaskItem? parent = S.Task(_t.ParentId);
        var host = new ContentControl();
        void Refresh()
        {
            var secs = new List<Section?> { null }; secs.AddRange(target.Sections);
            var parents = new List<TaskItem?> { null };
            parents.AddRange(S.AllTasks(target).Where(z => z != _t && !S.AllDescendants(_t).Contains(z)).OrderBy(z => z.Number));
            host.Content = K.Col(8,
                K.Label("Project"), K.Combo(S.Projects, target, p => p.Name, p => { target = p; section = null; parent = null; Refresh(); }, "Project"),
                K.Label("Section"), K.Combo(secs, secs.FirstOrDefault(z => z?.Id == section), z => z?.Name ?? "No section", z => section = z?.Id, "Section"),
                K.Label("Subtask of"), K.Combo(parents, parent, z => z == null ? "Nothing (a main task)" : $"{S.Key(z)} {z.Title}", z => parent = z, "Parent task"));
        }
        Refresh();
        var buttons = K.Row(8, K.Btn("Cancel", () => w!.Close()), K.Btn("Move", () =>
        {
            var oldKey = S.Key(_t);
            if (S.Move(_t, target, section, parent) is { } prob) { _x.Ctx.Toast(prob); return; }
            w!.Close();
            if (S.Key(_t) != oldKey) _x.Ctx.Toast($"Moved. Its new id is {S.Key(_t)} (links still work).");
        }, accent: true));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        w = new Window { Title = "Move task", Width = 400, SizeToContent = SizeToContent.Height, CanResize = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var bg = new Border { Padding = new Thickness(18), Child = K.Col(10, K.Text("Move \"" + _t.Title + "\"", 15, true), host, K.Faint("Moving to another project gives it (and its subtasks) new ids. Links keep working."), buttons) };
        K.Res(bg, Border.BackgroundProperty, "LedgeSolidBackground");
        w.Content = bg;
        w.Show(this);
    }

    void Duplicate()
    {
        var p = S.Project(_t.ProjectId)!;
        TaskItem Copy(TaskItem src, TaskItem? parent)
        {
            var n = S.AddTask(p, src.Title + (parent == null ? " (copy)" : ""), parent ?? S.Task(src.ParentId), src.SectionId);
            n.CategoryId = src.CategoryId; n.Priority = src.Priority; n.Start = src.Start; n.End = src.End;
            n.Alarm = new Alarm { Mode = src.Alarm.Mode, Minutes = src.Alarm.Minutes, At = src.Alarm.At };
            n.Notes = src.Notes.Select(b => new Block { Type = b.Type, Text = b.Text, Path = b.Path, Name = b.Name, Size = b.Size, Linked = b.Linked, SignedAt = b.SignedAt }).ToList();
            foreach (var b in n.Notes.Where(b => !b.Linked && b.Path.Length > 0))
                try { b.Path = _x.Persist.AddFile(_x.Persist.FullPath(b), b.Name); } catch { }
            n.LinkedProjects = src.LinkedProjects.ToList();
            foreach (var c in S.Children(src).ToList()) Copy(c, n);
            S.Edited(n);
            return n;
        }
        var copy = Copy(_t, null);
        _x.OpenTask(copy);
    }
}

static class FindExt
{
    public static TextBox? FindDescendantOfTypeTextBox(this Control c)
    {
        if (c is TextBox t) return t;
        if (c is Panel p) foreach (var ch in p.Children) if (ch is Control cc && cc.FindDescendantOfTypeTextBox() is { } r) return r;
        if (c is ContentControl cc2 && cc2.Content is Control inner) return inner.FindDescendantOfTypeTextBox();
        if (c is Decorator d && d.Child is Control dc) return dc.FindDescendantOfTypeTextBox();
        return null;
    }
}
