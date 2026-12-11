using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Material.Icons;

namespace Ledge.Ext.Tasks.Ui;

/// <summary>
/// Typing "/" in a text box opens a list of projects. Typing "/" again goes one level deeper (sections and tasks, then
/// subtasks). Enter, Tab or a click puts a link in the text: [[WEB]], [[WEB/Design]] or [[WEB-12]]. Esc closes it.
/// Also offers categories after "#" and statuses after "+".
/// </summary>
public sealed class LinkPicker
{
    readonly TextBox _box;
    readonly Store _store;
    readonly Popup _popup;
    readonly StackPanel _list = new() { Spacing = 1 };
    readonly TextBlock _crumb;
    List<(string Label, string Insert, string Kind, object? Item, string? Extra)> _items = new();
    int _sel;
    int _tokenStart = -1;
    bool _inserting;

    static readonly Regex SlashRx = new(@"(?:^|\s)(/[^\[\]\n]{0,120})$", RegexOptions.Compiled);
    static readonly Regex TagRx = new(@"(?:^|\s)([#+][^\s\[\]#+]{0,40})$", RegexOptions.Compiled);

    public LinkPicker(TextBox box, Store store)
    {
        _box = box; _store = store;
        _crumb = K.Faint("", 11);
        var panel = K.Col(4, _crumb, new ScrollViewer { Content = _list, MaxHeight = 260 }, K.Faint("/ go deeper · Enter link · Esc cancel", 10.5));
        var border = new Border { Child = panel, Padding = new Thickness(6), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Width = 340, BoxShadow = BoxShadows.Parse("0 6 20 0 #33000000") };
        K.Res(border, Border.BackgroundProperty, "LedgeSolidBackground");
        K.Res(border, Border.BorderBrushProperty, "LedgeStroke");
        _popup = new Popup { Child = border, PlacementTarget = box, Placement = PlacementMode.Bottom, IsLightDismissEnabled = true };
        box.TextChanged += (_, _) => { if (!_inserting) Update(); };
        box.AddHandler(InputElement.KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        box.LostFocus += (_, _) => Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (!_box.IsFocused) Close(); }, TimeSpan.FromMilliseconds(200));
    }

    public bool IsOpen => _popup.IsOpen;
    void Close() { _popup.IsOpen = false; _tokenStart = -1; }

    void Update()
    {
        var text = _box.Text ?? "";
        var caret = Math.Clamp(_box.CaretIndex, 0, text.Length);
        var before = text[..caret];
        var m = SlashRx.Match(before);
        if (m.Success) { _tokenStart = m.Groups[1].Index; BuildSlash(m.Groups[1].Value); return; }
        var t = TagRx.Match(before);
        if (t.Success) { _tokenStart = t.Groups[1].Index; BuildTag(t.Groups[1].Value); return; }
        Close();
    }

    void BuildTag(string token)
    {
        var q = token[1..];
        _items = new();
        if (token[0] == '#')
        {
            foreach (var c in _store.Db.Categories.Where(c => c.Name.Replace(" ", "").StartsWith(q, StringComparison.OrdinalIgnoreCase)))
                _items.Add((c.Name, "#" + c.Name.Replace(" ", "_") + " ", "category", c, c.Color));
            if (q.Length > 0 && _items.Count == 0) _items.Add(($"New category \"{q}\"", "#" + q + " ", "new", null, null));
            _crumb.Text = "CATEGORY";
        }
        else
        {
            foreach (var s in _store.Db.Statuses.Where(s => s.Name.Replace(" ", "").StartsWith(q, StringComparison.OrdinalIgnoreCase) || s.Name.Split(' ').Any(w => w.StartsWith(q, StringComparison.OrdinalIgnoreCase))))
                _items.Add((s.Name, "+" + s.Name.Replace(" ", "") + " ", "status", s, s.Color));
            _crumb.Text = "STATUS";
        }
        Show();
    }

    void BuildSlash(string token)
    {
        // "/Web site/Design/Hom" → resolved parts ["Web site","Design"], filter "Hom"
        var parts = token[1..].Split('/');
        var filter = parts[^1].Trim();
        object? at = null; // null = all projects, Project, (Project, Section), TaskItem
        var crumbs = new List<string>();
        foreach (var part in parts[..^1])
        {
            var p = part.Trim();
            var next = Children(at).FirstOrDefault(c => c.Label.Equals(p, StringComparison.OrdinalIgnoreCase))
                    is { Item: not null } exact ? exact : Children(at).FirstOrDefault(c => c.Label.StartsWith(p, StringComparison.OrdinalIgnoreCase) || c.Label.Contains(p, StringComparison.OrdinalIgnoreCase));
            if (next.Item == null) { Close(); return; }
            at = next.Item; crumbs.Add(next.Label);
        }
        _items = Children(at).Where(c => filter.Length == 0 || c.Label.Contains(filter, StringComparison.OrdinalIgnoreCase) || (c.Extra ?? "").StartsWith(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => filter.Length > 0 && !c.Label.StartsWith(filter, StringComparison.OrdinalIgnoreCase)).Take(40).ToList();
        if (at != null) _items.Insert(0, (crumbs[^1] + " (link this)", InsertFor(at), "self", at, null));
        _crumb.Text = crumbs.Count == 0 ? "PROJECTS" : string.Join(" › ", crumbs).ToUpperInvariant() + " ›";
        Show();
    }

    string InsertFor(object item) => item switch
    {
        Project p => $"[[{p.Key}]]",
        (Project p, Section s) => $"[[{p.Key}/{s.Name}]]",
        TaskItem t => $"[[{_store.Key(t)}]]",
        _ => "",
    };

    IEnumerable<(string Label, string Insert, string Kind, object? Item, string? Extra)> Children(object? at)
    {
        switch (at)
        {
            case null:
                foreach (var p in _store.Projects) yield return (p.Name, $"[[{p.Key}]]", "project", p, p.Key);
                break;
            case Project p:
                foreach (var s in p.Sections) yield return (s.Name, $"[[{p.Key}/{s.Name}]]", "section", (p, s), null);
                foreach (var t in _store.TopTasks(p).Where(t => t.SectionId == null || p.Sections.All(s => s.Id != t.SectionId))) yield return (t.Title, $"[[{_store.Key(t)}]]", "task", t, _store.Key(t));
                break;
            case ValueTuple<Project, Section> ps:
                foreach (var t in _store.TopTasks(ps.Item1).Where(t => t.SectionId == ps.Item2.Id)) yield return (t.Title, $"[[{_store.Key(t)}]]", "task", t, _store.Key(t));
                break;
            case TaskItem t:
                foreach (var c in _store.Children(t)) yield return (c.Title, $"[[{_store.Key(c)}]]", "task", c, _store.Key(c));
                break;
        }
    }

    void Show()
    {
        _list.Children.Clear();
        _sel = Math.Clamp(_sel, 0, Math.Max(0, _items.Count - 1));
        if (_items.Count == 0) _list.Children.Add(K.Dim("Nothing matches.", 12));
        for (var i = 0; i < _items.Count; i++)
        {
            var (label, _, kind, item, extra) = _items[i];
            var idx = i;
            Control lead = kind switch
            {
                "project" => K.Dot(((Project)item!).Color),
                "section" => K.Icon(MaterialIconKind.FolderOutline, 14),
                "category" or "status" => K.Dot(extra!),
                "self" => K.Icon(MaterialIconKind.LinkVariant, 14),
                _ => K.Icon(_store.IsFinished((TaskItem)item!) ? MaterialIconKind.CheckCircle : MaterialIconKind.CheckboxBlankCircleOutline, 14),
            };
            var right = kind is "task" or "project" ? (Control)K.IdChip(extra ?? "") : kind == "section" ? K.Faint("section") : new Panel();
            var row = new Border { Padding = new Thickness(8, 5), CornerRadius = new CornerRadius(7), Child = K.Split(K.Row(8, lead, K.Text(label, 12.5, wrap: false)), right) };
            if (i == _sel) K.Res(row, Border.BackgroundProperty, "LedgeAccentSoftFill");
            K.Clickable(row, () => { _sel = idx; Pick(false); });
            _list.Children.Add(row);
        }
        _popup.IsOpen = true;
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (!_popup.IsOpen) return;
        switch (e.Key)
        {
            case Key.Down: _sel = Math.Min(_sel + 1, _items.Count - 1); Show(); e.Handled = true; break;
            case Key.Up: _sel = Math.Max(_sel - 1, 0); Show(); e.Handled = true; break;
            case Key.Escape: Close(); e.Handled = true; break;
            case Key.Enter or Key.Tab when _items.Count > 0: Pick(false); e.Handled = true; break;
            case Key.OemQuestion or Key.Divide when _items.Count > 0 && _items[_sel].Kind is "project" or "section" or "task": Pick(true); e.Handled = true; break;
        }
    }

    /// <summary>Puts the chosen link in the text; with <paramref name="deeper"/>, writes its name and a "/" to go a level down.</summary>
    void Pick(bool deeper)
    {
        if (_sel < 0 || _sel >= _items.Count || _tokenStart < 0) return;
        var (label, insert, kind, _, _) = _items[_sel];
        var text = _box.Text ?? "";
        var caret = Math.Clamp(_box.CaretIndex, 0, text.Length);
        string rep;
        if (deeper)
        {
            var tok = text[_tokenStart..caret];
            var cut = tok.LastIndexOf('/');
            rep = tok[..(cut + 1)] + label + "/";
            _sel = 0;
        }
        else rep = kind is "category" or "status" or "new" ? insert : insert + " ";
        _inserting = true;
        _box.Text = text[.._tokenStart] + rep + text[caret..];
        _box.CaretIndex = _tokenStart + rep.Length;
        _inserting = false;
        if (deeper) Update(); else Close();
    }
}
