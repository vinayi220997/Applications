using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Primitives;
using Material.Icons;

namespace Ledge.Ext.Tasks.Ui;

/// <summary>Columns per status; drag a card to another column to change its status.</summary>
public sealed class BoardView : UserControl
{
    public BoardView(TasksExtension x, Project p)
    {
        var s = x.Store;
        var cols = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        foreach (var st in s.Db.Statuses)
        {
            var items = s.TopTasks(p).Where(t => t.StatusId == st.Id && !s.IsHidden(t)).ToList();
            var list = new StackPanel { Spacing = 6 };
            foreach (var t in items) list.Children.Add(Card(x, t));
            var drop = new Border { Height = 42, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1.5), Child = K.Faint("drop here"), IsVisible = false };
            ((TextBlock)drop.Child).HorizontalAlignment = HorizontalAlignment.Center;
            K.Res(drop, Border.BorderBrushProperty, "LedgeStroke");
            list.Children.Add(drop);
            var add = K.Link("Add", () => Dialogs.Prompt(this, "New task in " + st.Name, "What is the task?", "", title =>
            {
                if (title.Trim().Length == 0) return;
                var t = s.AddTask(p, title); s.SetStatus(t, st);
            }), MaterialIconKind.Plus);
            var head = K.Split(K.Row(6, K.Pill(st.Name, st.Color, small: false), K.Faint(items.Count.ToString())), add);
            var col = new Border { Width = 236, Padding = new Thickness(8), CornerRadius = new CornerRadius(12), Child = new DockPanel { Children = { head, new ScrollViewer { Content = list, Margin = new Thickness(0, 8, 0, 0) } } } };
            DockPanel.SetDock(head, Dock.Top);
            K.Res(col, Border.BackgroundProperty, "LedgeFill");
            DragDrop.SetAllowDrop(col, true);
            col.AddHandler(DragDrop.DragEnterEvent, (_, _) => drop.IsVisible = true);
            col.AddHandler(DragDrop.DragLeaveEvent, (_, _) => drop.IsVisible = false);
            col.AddHandler(DragDrop.DropEvent, (_, e) =>
            {
                drop.IsVisible = false;
                if (K.DroppedTask(e) is string id && s.Task(id) is { } t && t.StatusId != st.Id) s.SetStatus(t, st);
            });
            cols.Children.Add(col);
        }
        Content = new ScrollViewer { Content = cols, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Margin = new Thickness(0, 8, 0, 0) };
    }

    static Control Card(TasksExtension x, TaskItem t)
    {
        var s = x.Store;
        var col = K.Col(4, K.Text(t.Title, 13, true));
        if (s.IsFinished(t)) { ((TextBlock)col.Children[0]).TextDecorations = TextDecorations.Strikethrough; col.Opacity = 0.6; }
        var meta = new WrapPanel { ItemSpacing = 6, LineSpacing = 3 };
        if (s.Category(t.CategoryId) is { } c) meta.Children.Add(K.Pill(c.Name, c.Color));
        if (Fmt.Range(t.Start, t.End) is { Length: > 0 } r) meta.Children.Add(K.Faint("🕘 " + r));
        if (Store.AlarmTime(t) != null && !s.IsFinished(t)) meta.Children.Add(K.Faint("⏰"));
        var (d, n) = s.Progress(t);
        if (n > 0) meta.Children.Add(K.Faint($"☑ {d}/{n}"));
        if (t.Priority > 0) meta.Children.Add(K.Row(3, K.Dot(K.PriorityColors[t.Priority], 7), K.Faint(K.PriorityNames[t.Priority])));
        if (meta.Children.Count > 0) col.Children.Add(meta);
        col.Children.Add(K.Faint(s.Key(t), 10.5));
        var card = K.Card(col);
        K.Clickable(card, () => x.OpenTask(t), t.Title);
        card.ContextMenu = TaskMenu.For(x, t);
        K.DragSource(card, t.Id);
        return card;
    }
}

/// <summary>A month grid with the tasks on their days. Click a day to add a task on it.</summary>
public sealed class CalendarMonth : UserControl
{
    public CalendarMonth(TasksExtension x, DateTime month, Action<DateTime> go, Action<DateTime> addOn, Project? only)
    {
        var s = x.Store;
        var first = new DateTime(month.Year, month.Month, 1);
        var ws = s.Db.Settings.WeekStart;
        var start = first.AddDays(-(((int)first.DayOfWeek - (int)ws + 7) % 7));
        var head = K.Split(K.Text(first.ToString("MMMM yyyy"), 15, true),
            K.IconBtn(MaterialIconKind.ChevronLeft, "Previous month", () => go(first.AddMonths(-1))),
            K.Btn("Today", () => go(DateTime.Today)),
            K.IconBtn(MaterialIconKind.ChevronRight, "Next month", () => go(first.AddMonths(1))));
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        for (var i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var i = 0; i < 6; i++) grid.RowDefinitions.Add(new RowDefinition(new GridLength(1, GridUnitType.Star)));
        for (var i = 0; i < 7; i++)
        {
            var dn = K.Faint(start.AddDays(i).ToString("ddd")); dn.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(dn, i); grid.Children.Add(dn);
        }
        var tasks = s.Db.Tasks.Where(t => (t.Start ?? t.End) != null && (only == null || t.ProjectId == only.Id)).ToList();
        for (var w = 0; w < 6; w++)
            for (var d = 0; d < 7; d++)
            {
                var day = start.AddDays(w * 7 + d);
                var items = tasks.Where(t => On(t, day)).OrderBy(t => t.Start ?? t.End).ToList();
                var cell = new StackPanel { Spacing = 2 };
                var num = K.Text(day.Day.ToString(), 12, day.Date == DateTime.Today);
                if (day.Date == DateTime.Today) K.Res(num, TextBlock.ForegroundProperty, "LedgeAccent");
                else if (day.Month != month.Month) K.Res(num, TextBlock.ForegroundProperty, "LedgeTextTertiary");
                cell.Children.Add(num);
                foreach (var t in items.Take(3))
                {
                    var col = s.Category(t.CategoryId)?.Color ?? s.Project(t.ProjectId)?.Color ?? "#2563EB";
                    var tb = new TextBlock { Text = (t.Start is { } st && st.Date == day && st.TimeOfDay != TimeSpan.Zero ? st.ToString("HH:mm ") : "") + t.Title, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = K.Brush(col) };
                    if (s.IsFinished(t)) { tb.TextDecorations = TextDecorations.Strikethrough; tb.Opacity = 0.6; }
                    var chip = new Border { Child = tb, Background = K.Soft(col, 0x22), CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 1) };
                    K.Clickable(chip, () => x.OpenTask(t), t.Title);
                    K.DragSource(chip, t.Id);
                    cell.Children.Add(chip);
                }
                if (items.Count > 3) cell.Children.Add(K.Faint($"+{items.Count - 3} more", 10.5));
                var b = new Border { Child = cell, Padding = new Thickness(4), Margin = new Thickness(1), CornerRadius = new CornerRadius(6), MinHeight = 64, BorderThickness = new Thickness(1) };
                K.Res(b, Border.BorderBrushProperty, "LedgeDivider");
                b.Background = Brushes.Transparent;
                b.DoubleTapped += (_, _) => addOn(day);
                ToolTip.SetTip(b, "Double-click to add a task on " + day.ToString("ddd d MMM"));
                DragDrop.SetAllowDrop(b, true);
                b.AddHandler(DragDrop.DropEvent, (_, e) =>
                {
                    if (K.DroppedTask(e) is not string id || s.Task(id) is not { } t) return;
                    var basis = t.Start ?? t.End!.Value;
                    var shift = day.Date - basis.Date;
                    if (t.Start != null) t.Start = t.Start.Value + shift;
                    if (t.End != null) t.End = t.End.Value + shift;
                    if (t.Alarm.Mode == AlarmMode.At && t.Alarm.At != null) t.Alarm.At = t.Alarm.At.Value + shift;
                    s.Edited(t);
                });
                Grid.SetRow(b, w + 1); Grid.SetColumn(b, d);
                grid.Children.Add(b);
            }
        var dock = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        dock.Children.Add(new ScrollViewer { Content = grid });
        Content = dock;
    }

    static bool On(TaskItem t, DateTime day)
    {
        var a = (t.Start ?? t.End)!.Value.Date;
        var b = (t.End ?? t.Start)!.Value.Date;
        if (b < a) b = a;
        return day.Date >= a && day.Date <= b;
    }
}

/// <summary>Right-click menu of a task.</summary>
public static class TaskMenu
{
    public static ContextMenu For(TasksExtension x, TaskItem t)
    {
        var s = x.Store;
        var m = new ContextMenu();
        MenuItem Item(string text, MaterialIconKind k, Action a) { var i = new MenuItem { Header = text, Icon = K.Icon(k) }; i.Click += (_, _) => a(); return i; }
        m.Items.Add(Item("Open", MaterialIconKind.OpenInNew, () => x.OpenTask(t)));
        var status = new MenuItem { Header = "Status", Icon = K.Icon(MaterialIconKind.ProgressCheck) };
        foreach (var st in s.Db.Statuses) { var stc = st; var i = new MenuItem { Header = st.Name, Icon = K.Dot(st.Color) }; i.Click += (_, _) => s.SetStatus(t, stc); status.Items.Add(i); }
        m.Items.Add(status);
        var cat = new MenuItem { Header = "Category", Icon = K.Icon(MaterialIconKind.TagOutline) };
        foreach (var c in s.Db.Categories) { var cc = c; var i = new MenuItem { Header = c.Name, Icon = K.Dot(c.Color) }; i.Click += (_, _) => { t.CategoryId = cc.Id; s.Edited(t); }; cat.Items.Add(i); }
        var none = new MenuItem { Header = "None" }; none.Click += (_, _) => { t.CategoryId = null; s.Edited(t); }; cat.Items.Add(none);
        m.Items.Add(cat);
        var pri = new MenuItem { Header = "Priority", Icon = K.Icon(MaterialIconKind.Flag) };
        for (var p = 3; p >= 0; p--) { var pp = p; var i = new MenuItem { Header = K.PriorityNames[p], Icon = K.Dot(K.PriorityColors[p]) }; i.Click += (_, _) => { t.Priority = pp; s.Edited(t); }; pri.Items.Add(i); }
        m.Items.Add(pri);
        m.Items.Add(Item(x.Focusing(t) ? "Stop focus timer" : "Focus on this task", MaterialIconKind.TimerOutline, () => { if (x.Focusing(t)) x.StopFocus(); else x.StartFocus(t); }));
        m.Items.Add(new Separator());
        m.Items.Add(Item($"Copy ID ({s.Key(t)})", MaterialIconKind.BookmarkOutline, () => _ = x.Ctx.CopyTextAsync(s.Key(t))));
        m.Items.Add(Item("Copy Ledge link", MaterialIconKind.LinkVariant, () => _ = x.Ctx.CopyTextAsync(s.Link(t))));
        m.Items.Add(Item("Copy path", MaterialIconKind.FolderOutline, () => _ = x.Ctx.CopyTextAsync(s.PathOf(t))));
        m.Items.Add(Item("Copy as text (to share)", MaterialIconKind.ShareVariantOutline, () => { _ = x.Ctx.CopyTextAsync(s.ShareText(t)); x.Ctx.Toast("Copied. Paste it in WhatsApp, mail…"); }));
        m.Items.Add(new Separator());
        m.Items.Add(Item("Delete", MaterialIconKind.DeleteOutline, () =>
        {
            var n = s.AllDescendants(t).Count();
            Dialogs.Confirm(null, "Delete task", $"Delete \"{t.Title}\"{(n > 0 ? $" and its {n} subtask{(n == 1 ? "" : "s")}" : "")}?", "Delete", () => s.Remove(t));
        }));
        return m;
    }
}

/// <summary>Small windows: confirm, ask for text.</summary>
public static class Dialogs
{
    static Window Make(string title, Control body, double width = 380)
    {
        var w = new Window { Title = title, Width = width, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true, ShowInTaskbar = false };
        var bg = new Border { Padding = new Thickness(18), Child = body };
        K.Res(bg, Border.BackgroundProperty, "LedgeSolidBackground");
        w.Content = bg;
        return w;
    }

    public static void Confirm(Control? from, string title, string text, string ok, Action yes)
    {
        Window? w = null;
        var buttons = K.Row(8, K.Btn("Cancel", () => w!.Close()), K.Btn(ok, () => { w!.Close(); yes(); }, accent: true));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        w = Make(title, K.Col(14, K.Text(title, 15, true), K.Text(text), buttons));
        w.Show();
    }

    public static void Prompt(Control? from, string title, string label, string value, Action<string> done, string ok = "OK")
    {
        Window? w = null;
        var box = K.Field(label, value, label);
        void Go() { w!.Close(); done(box.Text ?? ""); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Go(); if (e.Key == Key.Escape) w!.Close(); };
        var buttons = K.Row(8, K.Btn("Cancel", () => w!.Close()), K.Btn(ok, Go, accent: true));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        w = Make(title, K.Col(12, K.Text(title, 15, true), box, buttons));
        w.Opened += (_, _) => { box.Focus(); box.SelectAll(); };
        w.Show();
    }

    public static Window Panel(string title, Control body, double width, double height)
    {
        var w = new Window { Title = title, Width = width, Height = height, WindowStartupLocation = WindowStartupLocation.CenterScreen, MinWidth = 360, MinHeight = 300 };
        var bg = new Border { Child = body };
        K.Res(bg, Border.BackgroundProperty, "LedgeSolidBackground");
        w.Content = bg;
        return w;
    }
}

/// <summary>Make, edit, archive and delete projects.</summary>
public static class ProjectDialogs
{
    public static ContextMenu Menu(TasksExtension x, Project p, Control from)
    {
        var s = x.Store;
        var m = new ContextMenu();
        MenuItem Item(string text, MaterialIconKind k, Action a) { var i = new MenuItem { Header = text, Icon = K.Icon(k) }; i.Click += (_, _) => a(); m.Items.Add(i); return i; }
        Item("Board view", MaterialIconKind.ViewColumnOutline, () => x.OpenBig("board", p.Id));
        Item("Edit project, code and sections", MaterialIconKind.PencilOutline, () => Edit(x, p, from, _ => { }));
        Item("Copy project code (" + p.Key + ")", MaterialIconKind.BookmarkOutline, () => _ = x.Ctx.CopyTextAsync(p.Key));
        Item("Export or share…", MaterialIconKind.ExportVariant, () => ExportWindow.Open(x, p, null));
        m.Items.Add(new Separator());
        Item(p.Archived ? "Bring back from archive" : "Archive (hide)", MaterialIconKind.ArchiveOutline, () => { p.Archived = !p.Archived; s.Edited(p); });
        Item("Delete project", MaterialIconKind.DeleteOutline, () =>
        {
            var n = s.AllTasks(p).Count();
            Dialogs.Confirm(from, "Delete project", $"Delete \"{p.Name}\" and its {n} task{(n == 1 ? "" : "s")}? This can't be undone (a Ledge backup can bring it back).", "Delete", () => s.DeleteProject(p));
        });
        return m;
    }

    public static void ShowArchived(TasksExtension x, Control from)
    {
        var m = new ContextMenu();
        foreach (var p in x.Store.Db.Projects.Where(p => p.Archived))
        {
            var i = new MenuItem { Header = "Bring back: " + p.Name, Icon = K.Dot(p.Color) };
            i.Click += (_, _) => { p.Archived = false; x.Store.Edited(p); };
            m.Items.Add(i);
        }
        m.Open(from);
    }

    public static void Edit(TasksExtension x, Project? p, Control from, Action<Project> done)
    {
        var s = x.Store;
        var isNew = p == null;
        var name = K.Field("Project name", p?.Name ?? "", "Like Website launch");
        var key = K.Field("Project code", p?.Key ?? "", "WEB");
        key.MaxLength = 6; key.Width = 110;
        var keyNote = K.Dim("The code starts every task id, like WEB-12. Changing it changes the ids; links keep working.", 11.5);
        var color = p?.Color ?? Store.Palette[s.Db.Projects.Count % Store.Palette.Length];
        var swatches = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        void Swatches()
        {
            swatches.Children.Clear();
            foreach (var c in Store.Palette)
            {
                var b = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = K.Brush(c), BorderThickness = new Thickness(c == color ? 3 : 0), BorderBrush = Brushes.White, BoxShadow = c == color ? BoxShadows.Parse("0 0 0 2 " + c) : default };
                var cc = c;
                K.Clickable(b, () => { color = cc; Swatches(); }, "Colour " + c);
                swatches.Children.Add(b);
            }
        }
        Swatches();
        var sections = p?.Sections.Select(z => new Section { Id = z.Id, Name = z.Name }).ToList() ?? new List<Section>();
        var secList = new StackPanel { Spacing = 4 };
        void Secs()
        {
            secList.Children.Clear();
            foreach (var sec in sections)
            {
                var box = K.Field("Section name", sec.Name);
                box.TextChanged += (_, _) => sec.Name = box.Text ?? "";
                var sc = sec;
                secList.Children.Add(K.Split(box,
                    K.IconBtn(MaterialIconKind.ArrowUp, "Move up", () => { var i = sections.IndexOf(sc); if (i > 0) { sections.RemoveAt(i); sections.Insert(i - 1, sc); Secs(); } }),
                    K.IconBtn(MaterialIconKind.Close, "Remove section", () => { sections.Remove(sc); Secs(); })));
            }
            secList.Children.Add(K.Link("Add section", () => { sections.Add(new Section { Name = "New section" }); Secs(); }, MaterialIconKind.Plus));
        }
        Secs();
        var err = K.Text(""); err.Foreground = K.Brush("#DC2626");
        Window? w = null;
        void SaveIt()
        {
            var k = (key.Text ?? "").Trim().ToUpperInvariant();
            if (k.Length > 0 && s.KeyProblem(k, p) is { } prob) { err.Text = prob; return; }
            var proj = p ?? s.AddProject(name.Text ?? "", k.Length > 0 ? k : null, color);
            proj.Name = (name.Text ?? "").Trim().Length > 0 ? name.Text!.Trim() : proj.Name;
            if (k.Length > 0) proj.Key = k;
            proj.Color = color;
            var removed = proj.Sections.Where(o => sections.All(n => n.Id != o.Id)).Select(o => o.Id).ToHashSet();
            foreach (var t in s.AllTasks(proj).Where(t => t.SectionId != null && removed.Contains(t.SectionId))) t.SectionId = null;
            proj.Sections = sections.Where(z => z.Name.Trim().Length > 0).ToList();
            s.Edited(proj);
            w!.Close();
            done(proj);
        }
        var buttons = K.Row(8, K.Btn("Cancel", () => w!.Close()), K.Btn(isNew ? "Make project" : "Save", SaveIt, accent: true));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var body = K.Col(8, K.Text(isNew ? "New project" : "Edit project", 16, true),
            K.Label("Name"), name, K.Label("Code"), K.Row(8, key, keyNote), K.Label("Colour"), swatches,
            K.Label("Sections (groups inside the project)"), secList, err, buttons);
        keyNote.Width = 300;
        w = new Window { Title = isNew ? "New project" : "Edit project", Width = 460, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true };
        var bg = new Border { Padding = new Thickness(18), Child = new ScrollViewer { Content = body, MaxHeight = 640 } };
        K.Res(bg, Border.BackgroundProperty, "LedgeSolidBackground");
        w.Content = bg;
        name.TextChanged += (_, _) => { if (isNew && (key.Tag as string) != "typed") key.Text = ""; };
        key.TextChanged += (_, _) => { if (key.IsFocused) key.Tag = "typed"; };
        w.Opened += (_, _) => name.Focus();
        w.Show();
    }
}

/// <summary>The board / list / calendar in a big window.</summary>
public sealed class BigWindow : Window
{
    public TasksView View { get; }
    public BigWindow(TasksExtension x)
    {
        Title = "Tasks";
        Width = 1180; Height = 760; MinWidth = 700; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        View = new TasksView(x, compact: false);
        var bg = new Border { Child = View };
        K.Res(bg, Border.BackgroundProperty, "LedgeSolidBackground");
        Content = bg;
    }
}

public static class SettingsWindow
{
    static Window? _w;
    public static void Open(TasksExtension x)
    {
        if (_w != null) { _w.Activate(); return; }
        _w = Dialogs.Panel("Tasks settings", new SettingsPage(x) { Margin = new Thickness(18) }, 620, 760);
        _w.Closed += (_, _) => _w = null;
        _w.Show();
    }
}

/// <summary>Shown instead of the panel while Tasks is locked.</summary>
public sealed class LockView : UserControl
{
    public LockView(TasksExtension x, Action reopen)
    {
        var msg = K.Dim("Tasks is locked. Unlock with your Password Wallet master password.");
        var btn = K.Btn("Unlock", async () => { if (await x.UnlockAsync()) reopen(); }, MaterialIconKind.LockOpenVariantOutline, accent: true);
        var c = K.Col(12, K.Res(K.Icon(MaterialIconKind.LockOutline, 36), Material.Icons.Avalonia.MaterialIcon.ForegroundProperty, "LedgeAccent"), K.Text("Tasks", 16, true), msg, btn);
        foreach (var ch in c.Children) ch.HorizontalAlignment = HorizontalAlignment.Center;
        msg.TextAlignment = TextAlignment.Center;
        c.Margin = new Thickness(30);
        c.VerticalAlignment = VerticalAlignment.Center;
        Width = 380; Height = 280;
        Content = c;
    }
}

/// <summary>The alarm card: shows near the bottom right, plays a sound, Start now / Snooze / Mark done.</summary>
public sealed class AlarmWindow : Window
{
    public AlarmWindow(TasksExtension x, TaskItem t)
    {
        var s = x.Store;
        Title = "Task alarm";
        Width = 380; SizeToContent = SizeToContent.Height; CanResize = false; Topmost = true; ShowInTaskbar = false;
        SystemDecorations = SystemDecorations.BorderOnly;
        var when = Store.AlarmTime(t);
        var lead = t.Start is { } st ? st > DateTime.Now.AddMinutes(1) ? $"starts in {(int)Math.Ceiling((st - DateTime.Now).TotalMinutes)} min" : "starting now" : "reminder";
        var head = K.Row(6, K.Icon(MaterialIconKind.AlarmBell, 15), K.Dim("TASK ALARM · " + lead, 11.5));
        var title = K.Text(t.Title, 16, true);
        var sub = K.Dim(string.Join(" · ", new[] { s.Project(t.ProjectId)?.Name, Fmt.Range(t.Start, t.End), s.Key(t) }.Where(z => !string.IsNullOrEmpty(z))));
        var snooze = K.Btn("Snooze", () => { }, MaterialIconKind.Sleep);
        snooze.Click += (_, _) => K.ShowMenu(snooze,
            ("5 minutes", MaterialIconKind.Sleep, () => { s.Snooze(t, 5); Close(); }),
            ("10 minutes", MaterialIconKind.Sleep, () => { s.Snooze(t, 10); Close(); }),
            ("30 minutes", MaterialIconKind.Sleep, () => { s.Snooze(t, 30); Close(); }),
            ("1 hour", MaterialIconKind.Sleep, () => { s.Snooze(t, 60); Close(); }));
        var buttons = new UniformGrid { Columns = 3, Children = {
            K.Btn("Start now", () => { s.SetStatus(t, s.WorkingStatus); Close(); }, MaterialIconKind.Play, accent: true),
            snooze,
            K.Btn("Mark done", () => { s.SetStatus(t, s.DoneStatus); Close(); }, MaterialIconKind.Check) } };
        foreach (var b in buttons.Children.OfType<Button>()) { b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Margin = new Thickness(2); }
        var open = K.Link("Open task", () => { x.OpenTask(t); Close(); }, MaterialIconKind.OpenInNew);
        var body = K.Col(6, K.Split(head, K.IconBtn(MaterialIconKind.Close, "Close", Close)), title, sub, buttons, open);
        var card = new Border { Child = body, Padding = new Thickness(16, 12), BorderThickness = new Thickness(5, 0, 0, 0), BorderBrush = K.Brush(s.Project(t.ProjectId)?.Color ?? "#2563EB") };
        K.Res(card, Border.BackgroundProperty, "LedgeSolidBackground");
        Content = card;
        Opened += (_, _) =>
        {
            var sc = Screens.Primary?.WorkingArea;
            if (sc is { } a) Position = new PixelPoint(a.Right - (int)(Bounds.Width * (Screens.Primary!.Scaling)) - 24, a.Bottom - (int)(Bounds.Height * Screens.Primary.Scaling) - 24);
        };
    }
}
