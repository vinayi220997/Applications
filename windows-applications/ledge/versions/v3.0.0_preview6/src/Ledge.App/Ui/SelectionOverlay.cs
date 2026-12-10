using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ledge.App.Platform;
using Ledge.Core;
using Material.Icons;
using SkiaSharp;

namespace Ledge.App.Ui;

public enum SelectTool { Rectangle, Ellipse, Polygon, Lasso, Window, Screen }
public enum SelectMode { New, Add, Subtract }

public sealed class SelectionOptions
{
    public SelectTool Tool { get; init; } = SelectTool.Rectangle;
    public SelectMode Mode { get; init; } = SelectMode.New;
    /// <summary>The tools offered (recording only takes rectangles, windows and screens).</summary>
    public SelectTool[] Tools { get; init; } = Enum.GetValues<SelectTool>();
    public string OkText { get; init; } = "Done";
    /// <summary>Several shapes, adding and subtracting (off for recording: one rectangle, window or screen).</summary>
    public bool Multiple { get; init; } = true;
}

/// <summary>What was selected: the shapes, the rectangle around them, and the window or screen when one was picked whole.</summary>
public sealed record SelectionResult(AreaSelection Selection, PxBox Extent, WindowInfo? Window, PixelRect? Screen)
{
    public PixelRect ExtentRect => new(Extent.X, Extent.Y, Extent.W, Extent.H);
    /// <summary>One plain rectangle: nothing needs blanking out.</summary>
    public bool IsPlainRectangle => Selection.Shapes.Count == 1 && Selection.Shapes[0].Kind == SelShapeKind.Rectangle && Selection.Shapes[0].Op == SelOp.Add;
}

/// <summary>
/// The frozen desktop, dimmed, with selection tools like a photo editor's: rectangle, ellipse, polygon by points (for text at
/// an angle), free-hand lasso, a whole window, a whole screen. Shift adds, Alt subtracts; shapes can be moved and reshaped by
/// their handles; Delete removes the chosen one, Ctrl+Z undoes. Enter or the OK button finishes, Esc or right-click cancels.
/// </summary>
public sealed class AreaOverlay : Window
{
    readonly PixelRect _vs;
    readonly Bitmap _image;
    readonly SelectionOptions _opt;
    readonly IReadOnlyList<WindowInfo> _windows;
    readonly IReadOnlyList<PixelRect> _screens;
    readonly TaskCompletionSource<SelectionResult?> _done = new();

    readonly List<SelShape> _shapes = new();
    readonly Dictionary<SelShape, object> _origin = new();   // WindowInfo or PixelRect (screen) a shape came from
    readonly Stack<(List<SelShape> Shapes, Dictionary<SelShape, object> Origin)> _undo = new();
    SelShape? _draft, _selected;
    SelOp _draftOp;
    bool _draftReplaces;
    Point _cursor;
    enum Drag { None, Drawing, Moving, Handle }
    Drag _drag;
    int _handle;
    Point _dragStart;
    List<SelPoint>? _dragOriginal;
    object? _hover;   // WindowInfo or PixelRect

    public SelectTool Tool { get; private set; }
    public SelectMode Mode { get; private set; }
    public static AreaOverlay? Current { get; private set; }
    public SelectionResult? Result { get; private set; }
    public IReadOnlyList<SelShape> Shapes => _shapes;
    public IReadOnlyList<WindowInfo> Windows => _windows;

    readonly Dictionary<SelectTool, ToggleButton> _toolButtons = new();
    readonly Dictionary<SelectMode, ToggleButton> _modeButtons = new();
    readonly TextBlock _hint = new() { Foreground = Brushes.White, FontSize = 12, Opacity = 0.9, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 760, TextAlignment = TextAlignment.Center };
    readonly Surface _surface;

    /// <summary>Kept for older callers: one rectangle (or the whole desktop on Enter), or null.</summary>
    public static async Task<PixelRect?> PickAsync(SKBitmap full, PixelRect vs) =>
        (await PickSelectionAsync(full, vs, new SelectionOptions())) is { } r ? r.ExtentRect : null;

    public static async Task<SelectionResult?> PickSelectionAsync(SKBitmap full, PixelRect vs, SelectionOptions options)
    {
        IReadOnlyList<WindowInfo> wins = Array.Empty<WindowInfo>();
        if (options.Tools.Contains(SelectTool.Window)) { try { wins = await Task.Run(() => AppHost.Platform.VisibleWindows()); } catch { } }
        var w = new AreaOverlay(full, vs, options, wins);
        Current = w;
        w.Show();
        w.Activate();
        if (CaptureService.TestPicker is { } t) _ = Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => t(w));
        var r = await w._done.Task;
        Current = null;
        return r;
    }

    AreaOverlay(SKBitmap full, PixelRect vs, SelectionOptions opt, IReadOnlyList<WindowInfo> windows)
    {
        _vs = vs; _opt = opt; _windows = windows;
        _screens = App.Bar?.Screens.All.Select(s => s.Bounds).ToList() ?? new List<PixelRect> { vs };
        _image = CaptureService.ToAvalonia(full);
        Tool = opt.Tools.Contains(opt.Tool) ? opt.Tool : opt.Tools[0];
        Mode = opt.Multiple ? opt.Mode : SelectMode.New;
        SystemDecorations = SystemDecorations.None;
        Topmost = true; ShowInTaskbar = false; CanResize = false;
        Background = Brushes.Black;
        Title = "Select an area";
        Position = vs.Position;
        Width = vs.Width; Height = vs.Height;   // corrected for scaling once opened
        Opened += (_, _) => { Width = vs.Width / RenderScaling; Height = vs.Height / RenderScaling; Position = vs.Position; };
        _surface = new Surface(this) { Cursor = new Cursor(StandardCursorType.Cross) };
        Content = new Panel { Children = { _surface, Toolbar() } };
        Closed += (_, _) => _done.TrySetResult(Result);
        UpdateChrome();
    }

    double Sc => RenderScaling > 0 ? RenderScaling : 1;
    SelPoint ToScreen(Point p) => new(p.X * Sc + _vs.X, p.Y * Sc + _vs.Y);
    Point ToLocal(SelPoint p) => new((p.X - _vs.X) / Sc, (p.Y - _vs.Y) / Sc);
    Point ToLocal(PixelPoint p) => new((p.X - _vs.X) / Sc, (p.Y - _vs.Y) / Sc);
    PxBox Limit => new(_vs.X, _vs.Y, _vs.Width, _vs.Height);

    // ------------------------------------------------------------------ toolbar

    static readonly (SelectTool Tool, string Name, MaterialIconKind Icon, string Key)[] ToolInfo =
    {
        (SelectTool.Rectangle, "Rectangle", MaterialIconKind.SelectDrag, "R"),
        (SelectTool.Ellipse, "Ellipse", MaterialIconKind.EllipseOutline, "E"),
        (SelectTool.Polygon, "Polygon by points", MaterialIconKind.VectorPolygon, "P"),
        (SelectTool.Lasso, "Free draw", MaterialIconKind.Gesture, "L"),
        (SelectTool.Window, "Window", MaterialIconKind.WindowMaximize, "W"),
        (SelectTool.Screen, "Screen", MaterialIconKind.Monitor, "S"),
    };

    Control Toolbar()
    {
        ToggleButton Toggle(string name, MaterialIconKind icon, string tip, Action click)
        {
            var b = new ToggleButton { Content = U.Row(4, U.Icon(icon, 16), new TextBlock { Text = name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }), Padding = new Thickness(8, 4), Focusable = false };
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => U.Safe(click);
            return b;
        }
        Button Act(string name, MaterialIconKind icon, string tip, Action click, bool accent = false)
        {
            var b = new Button { Content = U.Row(4, U.Icon(icon, 16), new TextBlock { Text = name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }), Padding = new Thickness(8, 4), Focusable = false };
            if (accent) b.Classes.Add("accent");
            ToolTip.SetTip(b, tip);
            Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => U.Safe(click);
            return b;
        }
        var row = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var (tool, name, icon, key) in ToolInfo.Where(t => _opt.Tools.Contains(t.Tool)))
        {
            var t = tool;
            var b = Toggle(name, icon, $"{name} ({key})", () => SetTool(t));
            Avalonia.Automation.AutomationProperties.SetName(b, "Tool " + name);
            _toolButtons[tool] = b; row.Children.Add(b);
        }
        if (_opt.Multiple)
        {
            row.Children.Add(new Border { Width = 1, Height = 22, Margin = new Thickness(6, 0), Background = new SolidColorBrush(Color.FromArgb(0x60, 255, 255, 255)) });
            foreach (var (mode, name, icon, tip) in new[]
            {
                (SelectMode.New, "New", MaterialIconKind.CheckboxBlankOutline, "Each shape replaces the selection"),
                (SelectMode.Add, "Add", MaterialIconKind.PlusBoxOutline, "Each shape adds to the selection (or hold Shift)"),
                (SelectMode.Subtract, "Subtract", MaterialIconKind.MinusBoxOutline, "Each shape cuts from the selection (or hold Alt)"),
            })
            {
                var m = mode;
                var b = Toggle(name, icon, tip, () => SetMode(m));
                Avalonia.Automation.AutomationProperties.SetName(b, "Selection mode " + name);
                _modeButtons[mode] = b; row.Children.Add(b);
            }
        }
        row.Children.Add(new Border { Width = 1, Height = 22, Margin = new Thickness(6, 0), Background = new SolidColorBrush(Color.FromArgb(0x60, 255, 255, 255)) });
        row.Children.Add(Act("Undo", MaterialIconKind.Undo, "Undo (Ctrl+Z)", Undo));
        row.Children.Add(Act("Clear", MaterialIconKind.SelectionRemove, "Clear the selection", () => { Push(); _shapes.Clear(); _origin.Clear(); _selected = null; _draft = null; Changed(); }));
        row.Children.Add(Act("Cancel", MaterialIconKind.Close, "Cancel selection", () => Finish((SelectionResult?)null)));
        row.Children.Add(Act(_opt.OkText, MaterialIconKind.Check, "Done selecting", Complete, accent: true));
        foreach (var c in row.Children) c.Margin = new Thickness(2);
        var bar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x20, 0x20, 0x24)), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 0, 0),
            Child = U.Col(4, row, _hint), MaxWidth = 900,
        };
        bar.PointerPressed += (_, e) => e.Handled = true;
        // the toolbar sits on a dark strip whatever the app theme is
        return new ThemeVariantScope { RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark, Child = bar, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    }

    public void SetTool(SelectTool t)
    {
        if (!_opt.Tools.Contains(t)) return;
        Tool = t; _draft = null; _hover = null; Changed();
    }

    public void SetMode(SelectMode m) { if (_opt.Multiple) { Mode = m; Changed(); } }

    void UpdateChrome()
    {
        foreach (var (t, b) in _toolButtons) b.IsChecked = t == Tool;
        foreach (var (m, b) in _modeButtons) b.IsChecked = m == Mode;
        _hint.Text = Tool switch
        {
            SelectTool.Rectangle => "Drag a rectangle.",
            SelectTool.Ellipse => "Drag an ellipse or circle.",
            SelectTool.Polygon => "Click the corners; for tilted text start at the text's top-left and go along it. Double-click, Enter or click the first point to close. Backspace removes a point.",
            SelectTool.Lasso => "Hold the button and draw around the area.",
            SelectTool.Window => "Click a window.",
            _ => "Click a screen.",
        } + (_opt.Multiple ? " Shift adds, Alt subtracts. Drag a shape or its handles to adjust; Delete removes it." : " Drag the handles to adjust.")
          + $" Enter or {_opt.OkText}: finish • Esc: cancel" + (_shapes.Count == 0 ? " • Enter with nothing selected: whole desktop" : "");
        if (_selected != null && !_shapes.Contains(_selected)) _selected = null;
    }

    void Changed() { UpdateChrome(); _surface.InvalidateVisual(); }

    // ------------------------------------------------------------------ editing

    void Push()
    {
        _undo.Push((_shapes.Select(s => s.Clone()).ToList(), new Dictionary<SelShape, object>()));
        // origins follow by index
        var snap = _undo.Peek();
        for (var i = 0; i < _shapes.Count; i++) if (_origin.TryGetValue(_shapes[i], out var o)) snap.Origin[snap.Shapes[i]] = o;
    }

    public void Undo()
    {
        if (_draft != null) { _draft = null; Changed(); return; }
        if (_undo.Count == 0) return;
        var (shapes, origin) = _undo.Pop();
        _shapes.Clear(); _shapes.AddRange(shapes);
        _origin.Clear(); foreach (var kv in origin) _origin[kv.Key] = kv.Value;
        _selected = _shapes.LastOrDefault();
        Changed();
    }

    SelOp OpFor(KeyModifiers mods, out bool replaces)
    {
        replaces = false;
        if (_opt.Multiple && mods.HasFlag(KeyModifiers.Alt)) return SelOp.Subtract;
        if (_opt.Multiple && mods.HasFlag(KeyModifiers.Shift)) return SelOp.Add;
        if (Mode == SelectMode.Subtract) return SelOp.Subtract;
        replaces = Mode == SelectMode.New || !_opt.Multiple;
        return SelOp.Add;
    }

    /// <summary>Adds a finished shape (replacing the selection in New mode).</summary>
    public void Commit(SelShape s, bool replaces, object? origin = null)
    {
        if (!s.IsValid) return;
        Push();
        if (replaces) { _shapes.Clear(); _origin.Clear(); }
        _shapes.Add(s);
        if (origin != null) _origin[s] = origin;
        _selected = s;
        _draft = null;
        Changed();
    }

    /// <summary>Handle positions of a shape in screen px (rectangle/ellipse: corners; polygon: its points; lasso: none).</summary>
    static List<SelPoint> Handles(SelShape s)
    {
        if (s.Kind is SelShapeKind.Rectangle or SelShapeKind.Ellipse)
        {
            var (a, b) = (s.Points[0], s.Points[1]);
            double l = Math.Min(a.X, b.X), t = Math.Min(a.Y, b.Y), r = Math.Max(a.X, b.X), bt = Math.Max(a.Y, b.Y);
            return new() { new(l, t), new(r, t), new(r, bt), new(l, bt) };
        }
        return s.Kind == SelShapeKind.Polygon ? s.Points.ToList() : new();
    }

    int HandleAt(SelShape s, Point local)
    {
        var hs = Handles(s);
        for (var i = 0; i < hs.Count; i++)
        {
            var p = ToLocal(hs[i]);
            if (Math.Abs(p.X - local.X) <= 7 && Math.Abs(p.Y - local.Y) <= 7) return i;
        }
        return -1;
    }

    object? HoverAt(SelPoint p)
    {
        if (Tool == SelectTool.Window) return _windows.FirstOrDefault(w => w.Bounds.Contains(new PixelPoint((int)p.X, (int)p.Y)));
        if (Tool == SelectTool.Screen) { foreach (var s in _screens) if (s.Contains(new PixelPoint((int)p.X, (int)p.Y))) return s; }
        return null;
    }

    public void PressAt(Point local, KeyModifiers mods, int clickCount = 1)
    {
        var sp = ToScreen(local);
        _cursor = local;
        // polygon in progress: add a point, or close it
        if (Tool == SelectTool.Polygon && _draft != null)
        {
            var first = ToLocal(_draft.Points[0]);
            var nearFirst = _draft.Points.Count >= 3 && Math.Abs(first.X - local.X) <= 8 && Math.Abs(first.Y - local.Y) <= 8;
            if (nearFirst || clickCount >= 2) { ClosePolygon(); return; }
            _draft.Points.Add(sp);
            Changed();
            return;
        }
        var plain = (mods & (KeyModifiers.Shift | KeyModifiers.Alt)) == 0;
        // adjust: a handle of the chosen shape, or drag a shape to move it
        if (plain && _selected != null && HandleAt(_selected, local) is var h and >= 0)
        {
            Push(); _drag = Drag.Handle; _handle = h; _dragOriginal = _selected.Points.ToList(); _dragStart = local; return;
        }
        if (plain && (Mode != SelectMode.Subtract) && _shapes.LastOrDefault(s => s.Op == SelOp.Add && s.Contains(sp.X, sp.Y)) is { } hit
            && Tool is not (SelectTool.Window or SelectTool.Screen))
        {
            _selected = hit; Push(); _drag = Drag.Moving; _dragStart = local; _dragOriginal = hit.Points.ToList(); Changed(); return;
        }
        var op = OpFor(mods, out var replaces);
        switch (Tool)
        {
            case SelectTool.Rectangle:
            case SelectTool.Ellipse:
                _draft = Tool == SelectTool.Rectangle ? SelShape.Rect(sp.X, sp.Y, sp.X, sp.Y, op) : SelShape.Ellipse(sp.X, sp.Y, sp.X, sp.Y, op);
                _draftOp = op; _draftReplaces = replaces; _drag = Drag.Drawing; break;
            case SelectTool.Lasso:
                _draft = SelShape.Poly(new[] { sp }, op, lasso: true);
                _draftOp = op; _draftReplaces = replaces; _drag = Drag.Drawing; break;
            case SelectTool.Polygon:
                _draft = SelShape.Poly(new[] { sp }, op);
                _draftOp = op; _draftReplaces = replaces; break;
            case SelectTool.Window:
            case SelectTool.Screen:
                if (HoverAt(sp) is { } target)
                {
                    var r = target is WindowInfo wi ? wi.Bounds : (PixelRect)target;
                    var clipped = r.Intersect(_vs);
                    Commit(SelShape.Rect(clipped.X, clipped.Y, clipped.Right, clipped.Bottom, op), replaces, target);
                }
                break;
        }
        Changed();
    }

    public void MoveTo(Point local)
    {
        _cursor = local;
        var sp = ToScreen(local);
        switch (_drag)
        {
            case Drag.Drawing when _draft != null:
                if (_draft.Kind == SelShapeKind.Lasso)
                {
                    var last = ToLocal(_draft.Points[^1]);
                    if (Math.Abs(last.X - local.X) + Math.Abs(last.Y - local.Y) >= 2) _draft.Points.Add(sp);
                }
                else _draft.Points[1] = sp;
                break;
            case Drag.Moving when _selected != null && _dragOriginal != null:
            {
                var dx = (local.X - _dragStart.X) * Sc; var dy = (local.Y - _dragStart.Y) * Sc;
                for (var i = 0; i < _dragOriginal.Count; i++) _selected.Points[i] = new SelPoint(_dragOriginal[i].X + dx, _dragOriginal[i].Y + dy);
                _origin.Remove(_selected);   // moved: no longer exactly that window
                break;
            }
            case Drag.Handle when _selected != null && _dragOriginal != null:
                if (_selected.Kind is SelShapeKind.Rectangle or SelShapeKind.Ellipse)
                {
                    var hs = Handles(new SelShape { Kind = _selected.Kind, Points = _dragOriginal.ToList() });
                    _selected.Points[0] = hs[(_handle + 2) % 4];
                    _selected.Points[1] = sp;
                }
                else _selected.Points[_handle] = sp;
                _origin.Remove(_selected);
                break;
            default:
                if (Tool is SelectTool.Window or SelectTool.Screen) _hover = HoverAt(sp);
                break;
        }
        _surface.InvalidateVisual();
    }

    public void ReleaseAt(Point local)
    {
        MoveTo(local);
        var was = _drag; _drag = Drag.None;
        if (was == Drag.Drawing && _draft != null)
        {
            var d = _draft;
            if (d.IsValid) { _draft = null; Commit(d, _draftReplaces); }
            else { _draft = null; Changed(); }
        }
        else if (was is Drag.Moving or Drag.Handle) Changed();
    }

    void ClosePolygon()
    {
        if (_draft == null) return;
        var d = _draft;
        if (d.Points.Count >= 3 && d.IsValid) Commit(d, _draftReplaces);
        else { _draft = null; Changed(); }
    }

    public void DeleteSelected()
    {
        if (_selected == null) return;
        Push(); _shapes.Remove(_selected); _origin.Remove(_selected); _selected = _shapes.LastOrDefault(); Changed();
    }

    // ------------------------------------------------------------------ finishing

    /// <summary>The selection now (null if nothing is selected).</summary>
    public SelectionResult? CurrentResult()
    {
        var sel = new AreaSelection(_shapes.Select(s => s.Clone()));
        if (sel.IsEmpty) return null;
        var ext = sel.Extent(Limit);
        if (ext.IsEmpty) return null;
        WindowInfo? win = null; PixelRect? screen = null;
        if (_shapes.Count == 1 && _origin.TryGetValue(_shapes[0], out var o)) { win = o as WindowInfo; screen = o as PixelRect?; }
        return new SelectionResult(sel, ext, win, screen);
    }

    /// <summary>Finish with what is selected; with nothing selected, the whole desktop.</summary>
    public void Complete()
    {
        if (_draft != null && _draft.Kind == SelShapeKind.Polygon) ClosePolygon();
        var r = CurrentResult() ?? new SelectionResult(AreaSelection.Of(SelShape.Rect(_vs.X, _vs.Y, _vs.Right, _vs.Bottom)), Limit, null, null);
        Finish(r);
    }

    public void Finish(SelectionResult? r) { Result = r; _done.TrySetResult(r); Close(); }

    /// <summary>Kept for tests and older callers: finish with one rectangle (null cancels).</summary>
    public void Finish(PixelRect? r) =>
        Finish(r is { } b ? new SelectionResult(AreaSelection.Of(SelShape.Rect(b.X, b.Y, b.Right, b.Bottom)), new PxBox(b.X, b.Y, b.Width, b.Height), null, null) : null);

    // ------------------------------------------------------------------ input

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.Escape: if (_draft != null) { _draft = null; Changed(); } else Finish((SelectionResult?)null); break;
            case Key.Enter: if (_draft != null && Tool == SelectTool.Polygon) ClosePolygon(); else Complete(); break;
            case Key.Back: if (_draft is { Kind: SelShapeKind.Polygon } d && d.Points.Count > 1) { d.Points.RemoveAt(d.Points.Count - 1); Changed(); } break;
            case Key.Delete: DeleteSelected(); break;
            case Key.Z when ctrl: Undo(); break;
            case Key.R when !ctrl: SetTool(SelectTool.Rectangle); break;
            case Key.E when !ctrl: SetTool(SelectTool.Ellipse); break;
            case Key.P when !ctrl: SetTool(SelectTool.Polygon); break;
            case Key.L when !ctrl: SetTool(SelectTool.Lasso); break;
            case Key.W when !ctrl: SetTool(SelectTool.Window); break;
            case Key.S when !ctrl: SetTool(SelectTool.Screen); break;
            default: return;
        }
        e.Handled = true;
    }

    // ------------------------------------------------------------------ drawing

    Geometry ShapeGeometry(SelShape s)
    {
        if (s.Kind == SelShapeKind.Rectangle)
        {
            var (a, b) = (ToLocal(s.Points[0]), ToLocal(s.Points[1]));
            return new RectangleGeometry(new Rect(a, b).Normalize());
        }
        if (s.Kind == SelShapeKind.Ellipse)
        {
            var (a, b) = (ToLocal(s.Points[0]), ToLocal(s.Points[1]));
            return new EllipseGeometry(new Rect(a, b).Normalize());
        }
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.SetFillRule(FillRule.EvenOdd);
            c.BeginFigure(ToLocal(s.Points[0]), true);
            foreach (var p in s.Points.Skip(1)) c.LineTo(ToLocal(p));
            c.EndFigure(true);
        }
        return g;
    }

    Geometry? SelectionGeometry(bool withDraft)
    {
        var shapes = _shapes.ToList();
        if (withDraft && _draft != null && _draft.Kind != SelShapeKind.Polygon && _draft.IsValid)
        {
            if (_draftReplaces) shapes.Clear();
            shapes.Add(_draft);
        }
        Geometry? g = null;
        foreach (var s in shapes.Where(s => s.IsValid))
        {
            var sg = ShapeGeometry(s);
            if (s.Op == SelOp.Add) g = g == null ? sg : new CombinedGeometry(GeometryCombineMode.Union, g, sg);
            else if (g != null) g = new CombinedGeometry(GeometryCombineMode.Exclude, g, sg);
        }
        return g;
    }

    sealed class Surface : Control
    {
        readonly AreaOverlay _w;
        public Surface(AreaOverlay w) { _w = w; Focusable = false; }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
            {
                if (_w._draft != null) { _w._draft = null; _w.Changed(); } else _w.Finish((SelectionResult?)null);
                return;
            }
            e.Pointer.Capture(this);
            _w.PressAt(e.GetPosition(this), e.KeyModifiers, e.ClickCount);
        }

        protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); _w.MoveTo(e.GetPosition(this)); }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            e.Pointer.Capture(null);
            _w.ReleaseAt(e.GetPosition(this));
        }

        public override void Render(DrawingContext ctx)
        {
            var all = new Rect(Bounds.Size);
            ctx.DrawImage(_w._image, all);
            var dim = new SolidColorBrush(Color.FromArgb(0x78, 0, 0, 0));
            var sel = _w.SelectionGeometry(withDraft: true);
            if (sel == null) ctx.DrawRectangle(dim, null, all);
            else
            {
                ctx.DrawGeometry(dim, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), sel));
                ctx.DrawGeometry(null, new Pen(Brushes.Black, 2), sel);
                ctx.DrawGeometry(null, new Pen(Brushes.White, 1.2, new DashStyle(new double[] { 4, 3 }, 0)), sel);
            }
            var accent = new SolidColorBrush(Win11.Accent);
            // hovered window / screen
            if (_w._hover != null)
            {
                var r = _w._hover is WindowInfo wi ? wi.Bounds : (PixelRect)_w._hover;
                var rect = new Rect(_w.ToLocal(r.Position), _w.ToLocal(new PixelPoint(r.Right, r.Bottom)));
                ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x30, Win11.Accent.R, Win11.Accent.G, Win11.Accent.B)), new Pen(accent, 3), rect);
                var title = _w._hover is WindowInfo w2 ? (w2.Title.Length > 60 ? w2.Title[..59] + "…" : w2.Title) : $"Screen {r.Width} × {r.Height}";
                Label(ctx, title, rect.TopLeft + new Point(6, 6));
            }
            // polygon being drawn
            if (_w._draft is { Kind: SelShapeKind.Polygon } d)
            {
                var pts = d.Points.Select(_w.ToLocal).ToList();
                var pen = new Pen(accent, 2);
                for (var i = 1; i < pts.Count; i++) ctx.DrawLine(pen, pts[i - 1], pts[i]);
                ctx.DrawLine(new Pen(Brushes.White, 1, new DashStyle(new double[] { 3, 3 }, 0)), pts[^1], _w._cursor);
                foreach (var p in pts) ctx.DrawEllipse(Brushes.White, new Pen(accent, 1.5), p, 4, 4);
                ctx.DrawEllipse(null, new Pen(Brushes.White, 1.5), pts[0], 8, 8);
            }
            if (_w._draft is { Kind: SelShapeKind.Lasso } l && l.Points.Count > 1)
            {
                var pts = l.Points.Select(_w.ToLocal).ToList();
                var pen = new Pen(accent, 2);
                for (var i = 1; i < pts.Count; i++) ctx.DrawLine(pen, pts[i - 1], pts[i]);
            }
            // handles of the chosen shape
            if (_w._selected != null && _w._shapes.Contains(_w._selected))
            {
                foreach (var h in Handles(_w._selected))
                {
                    var p = _w.ToLocal(h);
                    ctx.DrawRectangle(Brushes.White, new Pen(accent, 1.5), new Rect(p.X - 4, p.Y - 4, 8, 8));
                }
                if (_w._selected.Op == SelOp.Subtract) Label(ctx, "cut", _w.ToLocal(Handles(_w._selected).FirstOrDefault()) + new Point(8, 8));
            }
            // size of the selection
            if (_w.CurrentResult() is { } res)
            {
                var e = res.Extent;
                var regions = res.Selection.Regions(_w.Limit);
                var text = $"{e.W} × {e.H}" + (regions.Count > 1 ? $" · {regions.Count} areas" : "") + (res.Window != null ? " · window" : "");
                var tl = _w.ToLocal(new PixelPoint(e.X, e.Y));
                var br = _w.ToLocal(new PixelPoint(e.Right, e.Bottom));
                Label(ctx, text, new Point(tl.X, tl.Y > 26 ? tl.Y - 24 : br.Y + 4));
            }
        }

        static void Label(DrawingContext ctx, string text, Point at)
        {
            var label = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 12, Brushes.White);
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xD0, 0x20, 0x20, 0x20)), null, new Rect(at.X, at.Y, label.Width + 10, label.Height + 4), 3, 3);
            ctx.DrawText(label, new Point(at.X + 5, at.Y + 2));
        }
    }
}
