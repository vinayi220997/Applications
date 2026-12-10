using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Material.Icons;

namespace Ledge.Ext.Tasks.Ui;

/// <summary>
/// The Tasks panel (from the bar, compact) and the big window: projects on the left; the chosen list, board or
/// calendar on the right; a search box and a one-line "add a task" box with symbols.
/// </summary>
public sealed class TasksView : UserControl
{
    readonly TasksExtension _x;
    readonly bool _compact;
    Store S => _x.Store;

    string _mode = "project";   // today, upcoming, alarm, project, search
    string? _projectId;
    string _view = "list";      // list, board, calendar
    string _group = "status";   // status, section
    DateTime _month = DateTime.Today;
    string _search = "";
    readonly HashSet<string> _showDone = new();
    readonly HashSet<string> _expanded = new();
    bool _queued;

    bool _narrow;
    readonly StackPanel _side = new() { Spacing = 1 };
    readonly ContentControl _main = new();
    readonly TextBox _quick, _searchBox;
    readonly TextBlock _quickHint;
    readonly LinkPicker _picker;

    public TasksView(TasksExtension x, bool compact)
    {
        _x = x; _compact = compact;
        var st = S.Db.Settings;
        _projectId = S.Project(st.LastProjectId)?.Id ?? S.Projects.FirstOrDefault()?.Id;
        if (_projectId == null) _mode = "today";
        _view = compact ? "list" : st.View;

        _searchBox = K.Field("Search tasks", "", "Search, or paste an id like WEB-12");
        _searchBox.InnerLeftContent = K.Res(K.Icon(MaterialIconKind.Magnify, 15), Material.Icons.Avalonia.MaterialIcon.ForegroundProperty, "LedgeText2");
        _searchBox.TextChanged += (_, _) =>
        {
            _search = _searchBox.Text ?? "";
            if (_search.Trim().Length > 0) _mode = "search"; else if (_mode == "search") _mode = _projectId != null ? "project" : "today";
            Rebuild();
        };
        _searchBox.KeyDown += (_, e) => { if (e.Key == Key.Enter && _x.OpenAny(_searchBox.Text ?? "")) { _searchBox.Text = ""; e.Handled = true; } };

        _quick = K.Field("Add a task", "", compact ? "Add a task…  (/ # @ ! ~ + >)" : "Add a task…   / project  # category  @ date  ! priority  ~ alarm  + status  > subtask of");
        _quick.InnerLeftContent = K.Res(K.Icon(MaterialIconKind.Plus, 16), Material.Icons.Avalonia.MaterialIcon.ForegroundProperty, "LedgeAccent");
        _quickHint = K.Faint("", 11);
        _quickHint.Margin = new Thickness(4, 2, 0, 0);
        _picker = new LinkPicker(_quick, S);
        _quick.TextChanged += (_, _) => UpdateHint();
        _quick.KeyDown += (_, e) => { if (e.Key == Key.Enter && !_picker.IsOpen) { AddFromQuick(); e.Handled = true; } };

        _narrow = compact;
        BuildShell();
        // in Ledge's side panel the same panel gets more room: switch to the wide layout
        SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 620;
            if (narrow != _narrow && (!compact || e.NewSize.Width > 0)) { _narrow = narrow; BuildShell(); Rebuild(); }
        };

        Rebuild();
        S.Changed += Queue;
        DetachedFromVisualTree += (_, _) => S.Changed -= Queue;
        AttachedToVisualTree += (_, _) => { S.Changed -= Queue; S.Changed += Queue; };
    }

    readonly ContentControl _scopeHost = new();

    /// <summary>Narrow (the bar's panel, about 400 px): a project picker on top, no sidebar, Ledge scrolls it.
    /// Wide (big window, Ledge's side panel): projects on the left.</summary>
    void BuildShell()
    {
        foreach (var c in new Control[] { _searchBox, _quick, _quickHint, _main, _side, _segHost, _scopeHost })
            if (c.Parent is Panel pp) pp.Children.Remove(c); else if (c.Parent is ContentControl cc) cc.Content = null; else if (c.Parent is Decorator d) d.Child = null; else if (c.Parent is ScrollViewer sv) sv.Content = null;
        if (_narrow)
        {
            var big = K.IconBtn(MaterialIconKind.ArrowExpand, "Open in a big window", () => _x.OpenBig(_view == "list" ? "board" : _view, _projectId));
            var bar = K.Split(_scopeHost, _segHost, big);
            Content = K.Col(6, bar, _searchBox, _quick, _quickHint, _main);
            Width = double.NaN; Height = double.NaN;
            return;
        }
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("210,*") };
        var sideScroll = new ScrollViewer { Content = _side, Padding = new Thickness(8, 10) };
        var sideBorder = new Border { Child = sideScroll, BorderThickness = new Thickness(0, 0, 1, 0) };
        K.Res(sideBorder, Border.BorderBrushProperty, "LedgeDivider");
        K.Res(sideBorder, Border.BackgroundProperty, "LedgeLayerBackground");
        root.Children.Add(sideBorder);
        var right = new DockPanel { Margin = new Thickness(12, 10, 12, 8) };
        var top = K.Col(6, _searchBox, _quick, _quickHint);
        DockPanel.SetDock(top, Dock.Top);
        right.Children.Add(top);
        right.Children.Add(_main);
        Grid.SetColumn(right, 1);
        root.Children.Add(right);
        var header = Header();
        var page = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        page.Children.Add(header);
        page.Children.Add(root);
        Content = page;
    }

    /// <summary>The narrow layout's picker: Today, Upcoming, With alarm, each project, new project.</summary>
    void BuildScope()
    {
        var items = new List<(string Label, string Mode, string? Id, string? Color, int Count)>
        {
            ("Today", "today", null, null, S.Today().Count()),
            ("Upcoming", "upcoming", null, null, S.Upcoming().Count()),
            ("With alarm", "alarm", null, null, S.WithAlarm().Count()),
        };
        foreach (var p in S.Projects) items.Add((p.Name, "project", p.Id, p.Color, S.AllTasks(p).Count(t => !S.IsFinished(t) && t.ParentId == null)));
        items.Add(("+ New project…", "new", null, null, 0));
        var combo = new ComboBox { MinWidth = 170, MaxWidth = 210, VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(combo, "Show");
        foreach (var it in items)
        {
            var row = K.Row(6);
            if (it.Color != null) row.Children.Add(K.Dot(it.Color));
            else if (it.Mode != "new") row.Children.Add(K.Icon(it.Mode switch { "today" => MaterialIconKind.WeatherSunny, "upcoming" => MaterialIconKind.CalendarMonthOutline, _ => MaterialIconKind.AlarmCheck }, 14));
            row.Children.Add(K.Text(it.Label, 13, wrap: false));
            if (it.Count > 0) row.Children.Add(K.Faint(it.Count.ToString()));
            combo.Items.Add(new ComboBoxItem { Content = row });
        }
        combo.SelectedIndex = Math.Max(0, items.FindIndex(i => i.Mode == _mode && (i.Mode != "project" || i.Id == _projectId)));
        combo.SelectionChanged += (_, _) =>
        {
            var it = items[Math.Max(0, combo.SelectedIndex)];
            if (it.Mode == "new") { NewProject(); return; }
            _mode = it.Mode; _projectId = it.Id ?? _projectId;
            if (it.Id != null) S.Db.Settings.LastProjectId = it.Id;
            if ((_searchBox.Text ?? "").Length > 0) _searchBox.Text = "";
            Rebuild();
        };
        _scopeHost.Content = combo;
    }

    /// <summary>Called by the big window to show a view.</summary>
    public void Show(string view, string? projectId)
    {
        _view = view;
        if (projectId != null) { _projectId = projectId; _mode = "project"; }
        Rebuild();
    }

    void Queue()
    {
        if (_queued) return;
        _queued = true;
        Dispatcher.UIThread.Post(() => { _queued = false; Rebuild(); }, DispatcherPriority.Background);
    }

    Border _segHost = new();

    Control Header()
    {
        var title = K.Row(8, K.Res(K.Icon(MaterialIconKind.CheckboxMarkedCircleOutline, 18), Material.Icons.Avalonia.MaterialIcon.ForegroundProperty, "LedgeAccent"), K.Text("Tasks", 15, true));
        var buttons = K.Row(4,
            _segHost,
            K.IconBtn(MaterialIconKind.CogOutline, "Tasks settings", () => SettingsWindow.Open(_x)));
        var g = K.Split(title, buttons);
        g.Margin = new Thickness(14, 8, 8, 8);
        var b = new Border { Child = g, BorderThickness = new Thickness(0, 0, 0, 1) };
        return K.Res(b, Border.BorderBrushProperty, "LedgeDivider");
    }

    void Rebuild()
    {
        var views = new[] { "list", "board", "calendar" };
        _segHost.Child = K.Segments(new[] { "List", "Board", "Calendar" }, Array.IndexOf(views, _view), i =>
        {
            var v = views[i];
            if (_narrow && v != "list") { _x.OpenBig(v, _projectId); return; }
            _view = v; S.Db.Settings.View = v; Rebuild();
        });
        if (_narrow) BuildScope(); else BuildSide();
        _main.Content = _mode == "search" ? SearchList()
            : _view == "calendar" ? new CalendarMonth(_x, _month, m => { _month = m; Rebuild(); }, d => { _quick.Text = $"@{d:d/M} "; _quick.Focus(); _quick.CaretIndex = _quick.Text.Length; }, _mode == "project" ? S.Project(_projectId) : null)
            : _view == "board" && _mode == "project" && S.Project(_projectId) is { } bp ? new BoardView(_x, bp)
            : ListView();
        UpdateHint();
    }

    // ---------- sidebar ----------

    void BuildSide()
    {
        _side.Children.Clear();
        SideItem(MaterialIconKind.WeatherSunny, "Today", S.Today().Count(), _mode == "today", () => { _mode = "today"; Rebuild(); }, null);
        SideItem(MaterialIconKind.CalendarMonthOutline, "Upcoming", S.Upcoming().Count(), _mode == "upcoming", () => { _mode = "upcoming"; Rebuild(); }, null);
        SideItem(MaterialIconKind.AlarmCheck, "With alarm", S.WithAlarm().Count(), _mode == "alarm", () => { _mode = "alarm"; Rebuild(); }, null);
        _side.Children.Add(K.Label("Projects"));
        foreach (var p in S.Projects)
        {
            var open = S.AllTasks(p).Count(t => !S.IsFinished(t) && t.ParentId == null);
            SideItem(null, p.Name, open, _mode == "project" && _projectId == p.Id, () =>
            {
                _mode = "project"; _projectId = p.Id; S.Db.Settings.LastProjectId = p.Id;
                if (_searchBox.Text?.Length > 0) _searchBox.Text = "";
                Rebuild();
            }, p);
        }
        var add = K.Link("New project", NewProject, MaterialIconKind.Plus);
        add.Margin = new Thickness(2, 4, 0, 0);
        _side.Children.Add(add);
        var archived = S.Db.Projects.Count(p => p.Archived);
        if (archived > 0)
            _side.Children.Add(K.Link($"Archived ({archived})", () => ProjectDialogs.ShowArchived(_x, this), MaterialIconKind.ArchiveOutline));
    }

    void SideItem(MaterialIconKind? icon, string name, int count, bool on, Action click, Project? p)
    {
        Control lead = icon is { } k ? K.Icon(k, 15) : K.Dot(p!.Color);
        var label = K.Text(name, 13, on, wrap: false);
        var cnt = K.Faint(count > 0 ? count.ToString() : "");
        var row = new Border { Padding = new Thickness(8, 6), CornerRadius = new CornerRadius(8), Child = K.Split(K.Row(8, lead, label), cnt) };
        if (on) { K.Res(row, Border.BackgroundProperty, "LedgeAccentSoftFill"); K.Res(label, TextBlock.ForegroundProperty, "LedgeAccent"); }
        K.Clickable(row, click, name);
        if (p != null)
        {
            row.ContextMenu = ProjectDialogs.Menu(_x, p, this);
            // drop a task here to move it to this project
            DragDrop.SetAllowDrop(row, true);
            row.AddHandler(DragDrop.DropEvent, (_, e) =>
            {
                if (K.DroppedTask(e) is string id && S.Task(id) is { } t && t.ProjectId != p.Id) { S.Move(t, p, null, null); _x.Ctx.Toast($"Moved to {p.Name} as {S.Key(t)}."); }
            });
        }
        _side.Children.Add(row);
    }

    void NewProject() => ProjectDialogs.Edit(_x, null, this, p => { _mode = "project"; _projectId = p.Id; S.Db.Settings.LastProjectId = p.Id; Rebuild(); });

    // ---------- quick add ----------

    void UpdateHint()
    {
        var text = _quick.Text ?? "";
        if (text.Trim().Length == 0)
        {
            _quickHint.Text = _mode == "project" && S.Project(_projectId) is { } p ? $"Adds to {p.Name}. Press Enter." : "Press Enter to add.";
            return;
        }
        var q = QuickAdd.Parse(S, text, DateTime.Now);
        var parts = new List<string>();
        var proj = q.Project ?? (_mode == "project" ? S.Project(_projectId) : null) ?? S.Project(S.Db.Settings.LastProjectId) ?? S.Projects.FirstOrDefault();
        parts.Add("→ " + (q.Parent != null ? $"subtask of {S.Key(q.Parent)}" : proj?.Name ?? "Inbox") + (q.SectionId != null && proj?.Sections.FirstOrDefault(s => s.Id == q.SectionId) is { } sec ? " › " + sec.Name : ""));
        if (q.Category != null) parts.Add(q.Category.Name); else if (q.CategoryName != null) parts.Add($"new category {q.CategoryName}");
        if (q.Status != null) parts.Add(q.Status.Name);
        if (q.Start != null || q.End != null) parts.Add(Fmt.Range(q.Start, q.End));
        if (q.Alarm != null) parts.Add("⏰ " + Fmt.AlarmText(new TaskItem { Alarm = q.Alarm }));
        if (q.Priority is > 0) parts.Add(K.PriorityNames[q.Priority.Value] + " priority");
        if (q.Links.Count > 0) parts.Add($"{q.Links.Count} link{(q.Links.Count == 1 ? "" : "s")}");
        _quickHint.Text = string.Join(" · ", parts) + (q.Problems.Count > 0 ? "   ⚠ " + string.Join(" ", q.Problems) : "");
    }

    void AddFromQuick()
    {
        var text = _quick.Text ?? "";
        if (text.Trim().Length == 0) return;
        var q = QuickAdd.Parse(S, text, DateTime.Now);
        var fallback = (_mode == "project" ? S.Project(_projectId) : null) ?? S.Project(S.Db.Settings.LastProjectId) ?? S.Projects.FirstOrDefault();
        if (_mode == "today" && q.Start == null && q.End == null) q.Start = DateTime.Today;
        var (t, problem) = q.Create(S, fallback);
        if (t == null) { _quickHint.Text = problem; return; }
        _quick.Text = "";
        if (_mode == "project" && t.ProjectId != _projectId) _x.Ctx.Toast($"Added {S.Key(t)} to {S.Project(t.ProjectId)?.Name}.");
        if (_projectId == null) { _projectId = t.ProjectId; if (_mode == "project") Rebuild(); }
    }

    // ---------- list ----------

    Control ListView()
    {
        var list = new StackPanel { Spacing = 4 };
        Control scroll = _narrow ? list : new ScrollViewer { Content = list, Margin = new Thickness(0, 6, 0, 0) };
        switch (_mode)
        {
            case "today":
                var today = S.Today().ToList();
                var overdue = today.Where(t => (t.End ?? t.Start) < DateTime.Now && (t.End ?? t.Start)!.Value.Date < DateTime.Today).ToList();
                if (overdue.Count > 0) { list.Children.Add(GroupHead("Overdue", "#DC2626", overdue.Count)); foreach (var t in overdue) list.Children.Add(Row(t, 0, true)); }
                var rest = today.Except(overdue).ToList();
                list.Children.Add(GroupHead("Today · " + DateTime.Today.ToString("ddd d MMM"), "#2563EB", rest.Count));
                foreach (var t in rest) list.Children.Add(Row(t, 0, true));
                if (today.Count == 0) list.Children.Add(Empty("Nothing due today", "Tasks with a date today or earlier show here."));
                break;
            case "upcoming":
                var up = S.Upcoming(14).ToList();
                foreach (var g in up.GroupBy(t => (t.Start ?? t.End)!.Value.Date))
                {
                    list.Children.Add(GroupHead(Fmt.Day(g.Key) + (Fmt.Day(g.Key).Length <= 9 ? " · " + g.Key.ToString("d MMM") : ""), "#7C3AED", g.Count()));
                    foreach (var t in g) list.Children.Add(Row(t, 0, true));
                }
                if (up.Count == 0) list.Children.Add(Empty("Nothing in the next two weeks", "Give tasks a date with @, like @fri 3pm."));
                break;
            case "alarm":
                var al = S.WithAlarm().ToList();
                foreach (var t in al) list.Children.Add(Row(t, 0, true, alarmFirst: true));
                if (al.Count == 0) list.Children.Add(Empty("No alarms set", "Add one with ~, like ~15m (15 minutes before the start)."));
                break;
            default:
                var p = S.Project(_projectId);
                if (p == null) { list.Children.Add(Empty("Make your first project", "A project holds tasks, like \"Website launch\" or \"Home\".")); list.Children.Add(K.Btn("New project", NewProject, MaterialIconKind.Plus, accent: true)); break; }
                list.Children.Add(ProjectHead(p));
                var top = S.TopTasks(p).ToList();
                if (top.Count == 0) list.Children.Add(Empty("No tasks yet", "Type in the box above and press Enter."));
                if (_group == "section")
                {
                    foreach (var sec in p.Sections.Select(s => (Id: (string?)s.Id, s.Name)).Prepend((Id: (string?)null, Name: "No section")))
                    {
                        var items = top.Where(t => (sec.Id == null ? t.SectionId == null || p.Sections.All(s => s.Id != t.SectionId) : t.SectionId == sec.Id) && !S.IsHidden(t)).ToList();
                        if (items.Count == 0 && sec.Id == null) continue;
                        list.Children.Add(GroupHead(sec.Name, p.Color, items.Count));
                        foreach (var t in items.OrderBy(t => S.IsFinished(t))) AddWithChildren(list, t, 0);
                    }
                }
                else
                {
                    foreach (var st in S.Db.Statuses)
                    {
                        var items = top.Where(t => t.StatusId == st.Id && !S.IsHidden(t)).ToList();
                        if (items.Count == 0 && st.Finished) continue;
                        if (items.Count == 0 && !st.Finished) continue;
                        var collapsed = st.Finished && !_showDone.Contains(p.Id);
                        var head = GroupHead(st.Name, st.Color, items.Count, collapsed ? "click to show" : st.Finished ? "click to hide" : null);
                        if (st.Finished) K.Clickable(head, () => { if (!_showDone.Remove(p.Id)) _showDone.Add(p.Id); Rebuild(); });
                        list.Children.Add(head);
                        if (!collapsed) foreach (var t in items) AddWithChildren(list, t, 0);
                    }
                    var hidden = top.Count(S.IsHidden);
                    if (hidden > 0) list.Children.Add(K.Faint($"{hidden} finished task{(hidden == 1 ? "" : "s")} older than {S.Db.Settings.HideFinishedAfterDays} days are hidden (Settings › Defaults)."));
                }
                break;
        }
        return scroll;
    }

    void AddWithChildren(StackPanel list, TaskItem t, int depth)
    {
        list.Children.Add(Row(t, depth, false));
        if (_expanded.Contains(t.Id)) foreach (var c in S.Children(t)) AddWithChildren(list, c, depth + 1);
    }

    Control SearchList()
    {
        var list = new StackPanel { Spacing = 4 };
        var res = S.Search(_search).ToList();
        list.Children.Add(K.Dim(res.Count == 0 ? "No tasks match." : $"{res.Count} found" + (S.Find(_search) != null ? " · press Enter to open" : "")));
        foreach (var t in res) list.Children.Add(Row(t, 0, true));
        return _narrow ? list : new ScrollViewer { Content = list, Margin = new Thickness(0, 6, 0, 0) };
    }

    Control ProjectHead(Project p)
    {
        var (d, n) = S.Progress(p);
        var info = K.Row(8, K.Dot(p.Color, 11), K.Text(p.Name, 15, true), K.IdChip(p.Key), K.Faint(n > 0 ? $"{d} of {n} done" : ""));
        var groupSeg = K.Segments(new[] { "By status", "By section" }, _group == "status" ? 0 : 1, i => { _group = i == 0 ? "status" : "section"; Rebuild(); });
        var more = K.IconBtn(MaterialIconKind.DotsHorizontal, "Project options", () => { });
        more.Click += (_, _) => ProjectDialogs.Menu(_x, p, this).Open(more);
        var links = S.LinksTo(p).Where(t => t.ProjectId != p.Id).ToList();
        var col = K.Col(4, K.Split(info, groupSeg, more));
        if (links.Count > 0) col.Children.Add(K.Faint("Linked from: " + string.Join(", ", links.Select(t => S.Key(t) + " " + t.Title).Take(4))));
        col.Margin = new Thickness(0, 0, 0, 4);
        return col;
    }

    static Border GroupHead(string name, string color, int count, string? note = null)
    {
        var r = K.Row(6, K.Pill(name, color), K.Faint(count.ToString()));
        if (note != null) r.Children.Add(K.Faint("(" + note + ")"));
        return new Border { Child = r, Padding = new Thickness(0, 8, 0, 2), Background = Brushes.Transparent };
    }

    static Control Empty(string title, string hint)
    {
        var c = K.Col(4, K.Text(title, 13.5, true), K.Dim(hint));
        c.Margin = new Thickness(4, 14);
        return c;
    }

    /// <summary>One task: tick, title, details; click opens it, right-click for quick changes, drag to move.</summary>
    Control Row(TaskItem t, int depth, bool showProject, bool alarmFirst = false)
    {
        var done = S.IsFinished(t);
        var tick = new Button { Width = 20, Height = 20, MinWidth = 0, MinHeight = 0, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
        if (done) { tick.Background = K.Brush("#16A34A"); tick.BorderBrush = K.Brush("#16A34A"); tick.Content = new Material.Icons.Avalonia.MaterialIcon { Kind = MaterialIconKind.Check, Width = 13, Height = 13, Foreground = Brushes.White }; }
        else { tick.Background = Brushes.Transparent; K.Res(tick, Button.BorderBrushProperty, "LedgeTextTertiary"); }
        AutomationProperties.SetName(tick, done ? "Mark not done: " + t.Title : "Mark done: " + t.Title);
        tick.Click += (_, _) => S.ToggleDone(t);

        var title = K.Text(t.Title, 13, true);
        if (done) { title.TextDecorations = TextDecorations.Strikethrough; K.Res(title, TextBlock.ForegroundProperty, "LedgeTextTertiary"); title.FontWeight = FontWeight.Normal; }
        var meta = new WrapPanel { ItemSpacing = 8, LineSpacing = 2, Margin = new Thickness(0, 3, 0, 0) };
        if (showProject && S.Project(t.ProjectId) is { } pr) meta.Children.Add(K.Row(4, K.Dot(pr.Color, 7), K.Faint(pr.Name + (t.ParentId != null ? " › " + S.Task(t.ParentId)?.Title : ""))));
        if (showProject || _group == "section") { if (S.Status(t.StatusId) is { } st && !(showProject && st == S.FirstStatus)) meta.Children.Add(K.Pill(st.Name, st.Color)); }
        if (S.Category(t.CategoryId) is { } cat) meta.Children.Add(K.Pill(cat.Name, cat.Color));
        if (Fmt.Range(t.Start, t.End) is { Length: > 0 } range)
        {
            var late = !done && (t.End ?? t.Start) < DateTime.Now && (t.End ?? t.Start)!.Value.Date < DateTime.Today;
            var rt = K.Faint("🕘 " + range);
            if (late) rt.Foreground = K.Brush("#DC2626");
            meta.Children.Add(rt);
        }
        if (Store.AlarmTime(t) is { } a && !done) meta.Children.Add(K.Faint("⏰ " + (alarmFirst ? Fmt.When(a) : Fmt.AlarmText(t))));
        var (cd, cn) = S.Progress(t);
        if (cn > 0) meta.Children.Add(K.Faint($"☑ {cd}/{cn}"));
        if (!showProject && _group == "status" && S.Section(t) is { } sec && t.ParentId == null) meta.Children.Add(K.Faint("Section: " + sec.Name));
        if (t.Notes.Any(b => b.Type is "file" or "image")) meta.Children.Add(K.Faint("📎 " + t.Notes.Count(b => b.Type is "file" or "image")));
        if (_x.Focusing(t)) meta.Children.Add(K.Pill("Focusing " + Fmt.Duration(_x.FocusSecondsNow(t)), "#DB2777"));
        meta.Children.Add(K.Faint(S.Key(t), 10.5));

        var body = K.Col(0, title);
        if (meta.Children.Count > 0) body.Children.Add(meta);
        Control right = t.Priority > 0 ? K.Row(4, K.Dot(K.PriorityColors[t.Priority], 8), K.Faint(K.PriorityNames[t.Priority])) : new Panel();

        Control lead = tick;
        if (cn > 0 && !showProject)
        {
            var open = _expanded.Contains(t.Id);
            var chev = K.IconBtn(open ? MaterialIconKind.ChevronDown : MaterialIconKind.ChevronRight, open ? "Hide subtasks" : "Show subtasks", () => { if (!_expanded.Remove(t.Id)) _expanded.Add(t.Id); Rebuild(); }, 14);
            chev.Padding = new Thickness(2); chev.VerticalAlignment = VerticalAlignment.Top;
            lead = K.Row(2, chev, tick);
        }
        else if (!showProject) { tick.Margin = new Thickness(22, 1, 0, 0); }

        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        g.Children.Add(lead);
        Grid.SetColumn(body, 1); g.Children.Add(body);
        Grid.SetColumn(right, 2); right.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(right);
        var card = K.Card(g, 10);
        card.Margin = new Thickness(depth * 26, 0, 0, 0);
        if (done) card.Opacity = 0.65;
        K.Clickable(card, () => _x.OpenTask(t), t.Title);
        card.ContextMenu = TaskMenu.For(_x, t);
        K.DragSource(card, t.Id);
        return card;
    }
}
