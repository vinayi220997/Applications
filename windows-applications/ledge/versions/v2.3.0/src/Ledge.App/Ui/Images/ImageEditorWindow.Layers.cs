using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;
using SkiaSharp;

namespace Ledge.App.Ui.Images;

/// <summary>Canvas tools that work on layers.</summary>
public enum DrawTool { Select, Text, Brush, Eraser, Line, Shape, Mask, Magic }

/// <summary>
/// The layer half of the editing canvas: one layer list shared by Drawing &amp; Elements (text, brush, line, shapes),
/// Background (remove / blur / colour behind the subject, with a selection brush) and Magic Eraser (content-aware
/// removal). The original picture is never painted on: layers live in the edit state (so one undo history covers
/// everything) and are flattened only when saving, copying or merging.
/// </summary>
public sealed partial class ImageEditorWindow
{
    const int TabDraw = 3, TabBackground = 4, TabEraser = 5;

    readonly Dictionary<string, byte[]> _assets = new();
    LayerDoc _docCache = new();
    string _docCacheJson = "\0";
    DrawTool _tool = DrawTool.Select;
    int _tab;
    TabControl _tabs = null!;

    // defaults for new elements (also what the property panel edits when nothing is selected)
    readonly EditLayer _defText = new() { Kind = LayerKind.Text, Text = "Your text", FontFamily = DefaultFont(), FontSize = 0.06f, Color = "#FFFFFFFF", StrokeColor = "#FF000000", StrokeWidth = 0.002f };
    readonly EditLayer _defLine = new() { Kind = LayerKind.Line, Color = "#FFE53935", StrokeWidth = 0.006f, EndCap = LineCap.Arrow };
    readonly EditLayer _defShape = new() { Kind = LayerKind.Shape, Shape = ShapeKind.Rectangle, Color = "#FF1E88E5", FillOpacity = 0.85f, StrokeColor = "#FFFFFFFF", StrokeWidth = 0.004f };
    readonly BrushStroke _defBrush = new() { Size = 0.012f, Color = "#FFE53935", Hardness = 0.85f };

    // render caches
    SKBitmap? _baseCache; ImageEditState? _baseKey; int _baseVer;
    SKBitmap? _prefix; string? _prefixKey;
    SKBitmap? _fullBase; ImageEditState? _fullBaseKey;
    readonly object _fullLock = new();

    // canvas interaction
    readonly Canvas _layerOverlay = new() { Background = Brushes.Transparent, IsVisible = false, Cursor = new Cursor(StandardCursorType.Arrow) };
    readonly Ellipse _cursorRing = new() { Stroke = Brushes.White, StrokeThickness = 1.5, IsHitTestVisible = false, IsVisible = false };
    readonly Ellipse _cursorRing2 = new() { Stroke = Brushes.Black, StrokeThickness = 1, IsHitTestVisible = false, IsVisible = false, StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 3, 3 } };
    string? _drag;           // "move", "tl", "tr", "br", "bl", "rot", "p1", "p2", "new-shape", "new-line", "stroke", "mask", "magic"
    LayerDoc? _dragDoc; EditLayer? _dragOrig; SKPoint _dragStartPx; SKPoint _lastPx; bool _marqueeAdd;
    bool Dragging => _drag != null;

    // layer panel
    StackPanel _layerList = null!;
    StackPanel _drawProps = null!;
    string? _layerListKey;
    Slider _layerOpacity = null!;
    bool _layerSyncing;
    readonly Dictionary<DrawTool, ToggleButton> _toolButtons = new();

    // background
    BackgroundMode _bgMode = BackgroundMode.Remove;
    bool _maskAdd = true, _maskTargetSubject = true, _showMask = true;
    float _maskSize = 0.03f, _maskHard = 0.6f;
    SelectionMask? _workMask;   // the mask being brushed (shown live)
    readonly Stack<byte[]> _maskUndo = new(), _maskRedo = new();
    TextBlock _bgStatus = null!;
    StackPanel _bgEffect = null!;
    bool _bgBusy;

    // magic eraser
    SelectionMask? _eraseMask;
    float _eraseSize = 0.035f, _eraseHard = 0.8f, _eraseOpacity = 1f;
    bool _eraseAdd = true, _eraseOnRelease = true, _compare;
    readonly Stack<byte[]> _eraseUndo = new(), _eraseRedo = new();
    CancellationTokenSource? _eraseCts;
    ProgressBar _eraseProgress = null!;
    TextBlock _eraseStatus = null!;
    Button _eraseCancel = null!;
    Task? _eraseTask;

    // ------------------------------------------------------------------ public surface (self-test and other tools)

    public LayerDoc Doc => DocFor(_live.Layers);
    public EditLayer? Selected => _selId == null ? null : Doc.Find(_selId);
    public DrawTool Tool => _tool;
    public bool Busy => _eraseTask is { IsCompleted: false } || _bgBusy;
    public Task? EraseTask => _eraseTask;
    public SelectionMask? EraseMask => _eraseMask;
    public string EraseStatus => _eraseStatus.Text ?? "";
    public string BackgroundStatus => _bgStatus.Text ?? "";
    public Canvas LayerOverlay => _layerOverlay;
    public StackPanel LayerList => _layerList;
    public StackPanel DrawProps => _drawProps;
    public bool Comparing => _compare;
    public int PreviewWidth => _baseCache?.Width ?? 1;
    public int PreviewHeight => _baseCache?.Height ?? 1;
    public void SelectTab(int i) => _tabs.SelectedIndex = i;
    public void SetTool(DrawTool t) { _tool = t; SyncToolButtons(); RebuildProps(); UpdateCursor(); }
    public void Select(string? id) { _selId = id; RebuildProps(); RefreshLayers(force: true); DrawLayerOverlay(); }
    public void SetBackgroundMode(BackgroundMode m) { _bgMode = m; ChangeBackground(l => l.Mode = m); }
    public void SetMaskBrush(bool add, bool targetSubject) { _maskAdd = add; _maskTargetSubject = targetSubject; }
    public void SetEraseOnRelease(bool on) => _eraseOnRelease = on;

    /// <summary>Screen point (in the layer overlay) of a fraction of the picture.</summary>
    public Point ScreenOf(float fx, float fy)
    {
        var a = ImageArea();
        return new Point(a.X + fx * a.Width, a.Y + fy * a.Height);
    }

    static string DefaultFont()
    {
        try
        {
            var families = SKFontManager.Default.FontFamilies.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in new[] { "Segoe UI", "Arial", "Inter", "DejaVu Sans", "Liberation Sans" })
                if (families.Contains(f)) return f;
        }
        catch { }
        return "Segoe UI";
    }

    // ------------------------------------------------------------------ the layer document

    LayerDoc DocFor(string json)
    {
        if (json == _docCacheJson) return _docCache;
        _docCache = string.IsNullOrEmpty(json) ? new LayerDoc { Assets = _assets } : LayerDoc.FromJson(json, _assets);
        _docCacheJson = json;
        return _docCache;
    }

    static string JsonOf(LayerDoc d) => d.Layers.Count == 0 ? "" : d.ToJson();

    /// <summary>A copy of the document to change; pass it to <see cref="PushDoc"/> or <see cref="LiveDoc"/>.</summary>
    LayerDoc EditDoc() => Doc.Clone();

    void PushDoc(LayerDoc d) { Push(_live with { Layers = JsonOf(d) }); RefreshLayers(); }
    void LiveDoc(LayerDoc d) => Live(_live with { Layers = JsonOf(d) });

    /// <summary>Applies a change to the selected layer (as one undo step, or live while a slider moves).</summary>
    public void ChangeSelected(Action<EditLayer> change, bool live = false)
    {
        if (_selId == null) return;
        var d = EditDoc();
        var l = d.Find(_selId);
        if (l == null || l.Locked) return;
        change(l);
        if (live) LiveDoc(d); else PushDoc(d);
    }

    // ------------------------------------------------------------------ rendering

    SKBitmap BasePreview(ImageEditState shown)
    {
        var key = shown with { Layers = "" };
        if (_baseCache == null || _baseKey != key)
        {
            _baseCache?.Dispose();
            _baseCache = ImageEdit.Apply(_small, key, skipResize: true);
            _baseKey = key;
            _baseVer++;
        }
        return _baseCache;
    }

    /// <summary>The visible element layers' boxes around the picture (preview pixels), within one picture size of it.</summary>
    SKRect ContentBounds(LayerDoc d, int w, int h)
    {
        var r = new SKRect(0, 0, w, h);
        foreach (var l in d.Layers)
        {
            if (!l.Visible || !l.IsElement || LayerGeometry.Bounds(l, w, h) is not { } b) continue;
            var m = l.CanRotate && l.Rotation != 0 ? SKMatrix.CreateRotationDegrees(l.Rotation, b.MidX, b.MidY) : SKMatrix.Identity;
            foreach (var p in new[] { m.MapPoint(b.Left, b.Top), m.MapPoint(b.Right, b.Top), m.MapPoint(b.Right, b.Bottom), m.MapPoint(b.Left, b.Bottom) })
                r = SKRect.Union(r, new SKRect(p.X - 2, p.Y - 2, p.X + 2, p.Y + 2));
        }
        r.Intersect(new SKRect(-w, -h, 2 * w, 2 * h));
        return new SKRect(MathF.Floor(r.Left), MathF.Floor(r.Top), MathF.Ceiling(r.Right), MathF.Ceiling(r.Bottom));
    }

    /// <summary>The preview: picture edits, then layers (also those placed outside the picture), then the selection /
    /// eraser tint, over a checkerboard inside the picture. <paramref name="content"/> is the area it covers.</summary>
    SKBitmap RenderPreview(ImageEditState shown, out SKRect content)
    {
        var baseBmp = BasePreview(shown);
        int w = baseBmp.Width, h = baseBmp.Height;
        var doc = DocFor(shown.Layers);
        var editing = _cropMode || _perspMode;
        content = editing || doc.Layers.Count == 0 ? new SKRect(0, 0, w, h) : ContentBounds(doc, w, h);
        var result = new SKBitmap(new SKImageInfo((int)content.Width, (int)content.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var c = new SKCanvas(result);
        c.Clear(SKColors.Transparent);
        c.Translate(-content.Left, -content.Top);
        c.Save();
        c.ClipRect(new SKRect(0, 0, w, h));
        DrawChecker(c, w, h);
        c.Restore();
        if (editing || doc.Layers.Count == 0) { c.DrawBitmap(baseBmp, 0, 0); }
        else
        {
            var d = doc;
            if (_compare)
            {
                d = doc.Clone();
                foreach (var l in d.Layers) if (l.Kind == LayerKind.MagicEraser) l.Visible = false;
            }
            // picture edits (background, eraser) are slow: cache everything up to the last one
            var k = d.Layers.FindLastIndex(l => l.Kind is LayerKind.Background or LayerKind.MagicEraser) + 1;
            var pk = _baseVer + "|" + string.Join("\n", d.Layers.Take(k).Select(l => System.Text.Json.JsonSerializer.Serialize(l, JsonStore.Options)));
            if (_prefix == null || _prefixKey != pk)
            {
                _prefix?.Dispose();
                _prefix = k == 0 ? baseBmp.Copy() : LayerRenderer.Render(baseBmp, d, upTo: k);
                _prefixKey = pk;
            }
            c.DrawBitmap(_prefix, 0, 0);
            for (var i = k; i < d.Layers.Count; i++)
                if (d.Layers[i].Visible) LayerRenderer.DrawLayer(c, d.Layers[i], d, w, h);
        }
        // selection tint while working on the background, eraser strokes in red
        if (_tab == TabBackground && _showMask && !editing && CurrentMask() is { } m)
            Tint(c, _maskTargetSubject ? m : m.Inverted(), w, h, new SKColor(30, 136, 229, 110));
        if (_tab == TabEraser && _eraseMask != null && !editing)
            Tint(c, _eraseMask, w, h, new SKColor(229, 57, 53, 140));
        return result;
    }

    static void DrawChecker(SKCanvas c, int w, int h)
    {
        c.Clear(new SKColor(250, 250, 250));
        using var p = new SKPaint { Color = new SKColor(220, 220, 220) };
        const int s = 10;
        for (var y = 0; y < h; y += s)
            for (var x = (y / s % 2) * s; x < w; x += 2 * s) c.DrawRect(x, y, s, s, p);
    }

    static void Tint(SKCanvas c, SelectionMask m, int w, int h, SKColor col)
    {
        using var a = m.ToAlphaBitmap();
        using var p = new SKPaint { Color = col, FilterQuality = SKFilterQuality.Medium };
        c.DrawBitmap(a, SKRect.Create(0, 0, w, h), p);
    }

    /// <summary>The full-size picture with the picture edits (not the resize) applied, cached for the Magic Eraser.</summary>
    SKBitmap FullBase(ImageEditState s)
    {
        var key = s with { Layers = "", ResizeW = null, ResizeH = null };
        lock (_fullLock)
        {
            if (_fullBase == null || _fullBaseKey != key)
            {
                _fullBase?.Dispose();
                using var full = ImageTools.Load(_path);
                _fullBase = ImageEdit.Apply(full, key, skipResize: true);
                _fullBaseKey = key;
            }
            return _fullBase.Copy();
        }
    }

    /// <summary>Flattens the layers onto an exported picture: just the picture area, or the whole canvas (pictures and
    /// elements placed outside it too, on a transparent background).</summary>
    SKBitmap WithLayers(SKBitmap edited, ImageEditState s, bool whole = false)
    {
        var doc = DocFor(s.Layers);
        if (doc.Layers.Count == 0) return edited.Copy();
        if (!whole) return LayerRenderer.Render(edited, doc);
        int w = edited.Width, h = edited.Height;
        var r = ContentBounds(doc, w, h);
        if (r.Left >= 0 && r.Top >= 0 && r.Right <= w && r.Bottom <= h) return LayerRenderer.Render(edited, doc);
        var k = doc.Layers.FindLastIndex(l => l.Kind is LayerKind.Background or LayerKind.MagicEraser) + 1;
        using var prefix = k == 0 ? edited.Copy() : LayerRenderer.Render(edited, doc, upTo: k);
        var bmp = new SKBitmap(new SKImageInfo((int)r.Width, (int)r.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.Transparent);
        c.Translate(-r.Left, -r.Top);
        c.DrawBitmap(prefix, 0, 0);
        for (var i = k; i < doc.Layers.Count; i++) if (doc.Layers[i].Visible) LayerRenderer.DrawLayer(c, doc.Layers[i], doc, w, h);
        return bmp;
    }

    bool ExportNeedsAlpha(ImageEditState s) =>
        DocFor(s.Layers).Layers.Any(l => l.Visible && l.Kind == LayerKind.Background &&
            (l.Mode == BackgroundMode.Remove || (l.Mode == BackgroundMode.Color && LayerRenderer.ParseColor(l.Color, SKColors.White).Alpha < 255)));

    void DisposeLayerCaches()
    {
        _baseCache?.Dispose(); _prefix?.Dispose();
        lock (_fullLock) _fullBase?.Dispose();
        _eraseCts?.Cancel();
    }

    // ------------------------------------------------------------------ tabs

    void OnTabChanged(int i)
    {
        if (_tab == i) return;
        _tab = i;
        if (i < TabDraw) { if (_cropMode) { } }
        else
        {
            if (_cropMode) CancelCrop();
            if (_perspMode) CancelPerspective();
        }
        _tool = i switch { TabBackground => DrawTool.Mask, TabEraser => DrawTool.Magic, TabDraw => _tool is DrawTool.Mask or DrawTool.Magic ? DrawTool.Select : _tool, _ => DrawTool.Select };
        if (i != TabEraser && _compare) _compare = false;
        _layerOverlay.IsVisible = i >= TabDraw;
        SyncToolButtons();
        RebuildProps();
        UpdateCursor();
        Render();
    }

    Control DrawTab()
    {
        var p = U.Col(10);
        p.Children.Add(Heading("Tools"));
        var tools = U.Wrap(
            ToolButton(DrawTool.Select, MaterialIconKind.CursorDefaultOutline, "Select and move (drag a layer; corners resize, the round handle rotates)"),
            ToolButton(DrawTool.Text, MaterialIconKind.FormatText, "Text (click on the picture)"),
            ToolButton(DrawTool.Brush, MaterialIconKind.Brush, "Brush (draw on a brush layer)"),
            ToolButton(DrawTool.Eraser, MaterialIconKind.Eraser, "Eraser (erases the selected brush layer)"),
            ToolButton(DrawTool.Line, MaterialIconKind.VectorLine, "Line or arrow (drag)"),
            ToolButton(DrawTool.Shape, MaterialIconKind.ShapeOutline, "Shape (drag, Shift for a square or circle)"));
        foreach (var c in tools.Children) c.Margin = new Thickness(0, 0, 4, 4);
        p.Children.Add(tools);
        p.Children.Add(U.Caption("Every text, drawing, line and shape is its own layer: select it to change it, drag it to move, use the corner handles to resize and the round handle to rotate. Delete removes the selected layer."));
        p.Children.Add(U.Separator());
        _drawProps = U.Col(8);
        p.Children.Add(_drawProps);
        RebuildProps();
        return p;
    }

    static TextBlock Heading(string t) => U.Text(t, 14).Also(x => x.FontWeight = FontWeight.SemiBold);

    ToggleButton ToolButton(DrawTool t, MaterialIconKind icon, string tip)
    {
        var b = new ToggleButton { Content = U.Icon(icon, 18), Padding = new Thickness(8, 5), IsChecked = _tool == t };
        ToolTip.SetTip(b, tip);
        Avalonia.Automation.AutomationProperties.SetName(b, tip.Split(' ')[0] + " tool");
        b.Click += (_, _) => SetTool(t);
        _toolButtons[t] = b;
        return b;
    }

    void SyncToolButtons()
    {
        foreach (var (t, b) in _toolButtons) b.IsChecked = t == _tool;
    }

    // ------------------------------------------------------------------ properties panel (Drawing & Elements)

    /// <summary>What the property controls edit: the selected element, or the defaults for the current tool.</summary>
    EditLayer? PropTarget(out bool isLayer)
    {
        isLayer = false;
        if (Selected is { IsElement: true } s) { isLayer = true; return s; }
        return _tool switch { DrawTool.Text => _defText, DrawTool.Line => _defLine, DrawTool.Shape => _defShape, _ => null };
    }

    void SetProp(Action<EditLayer> change, bool live = false)
    {
        PropTarget(out var isLayer);
        if (isLayer) ChangeSelected(change, live);
        else
        {
            var t = _tool switch { DrawTool.Text => _defText, DrawTool.Line => _defLine, DrawTool.Shape => _defShape, _ => null };
            if (t != null) change(t);
        }
    }

    void RebuildProps()
    {
        if (_drawProps == null) return;
        _drawProps.Children.Clear();
        var target = PropTarget(out var isLayer);
        var sel = Selected;
        if (sel is { Locked: true, IsElement: true })
        {
            _drawProps.Children.Add(Heading(sel.Name));
            _drawProps.Children.Add(U.Caption("This layer is locked. Unlock it in the Layers panel to change it."));
            return;
        }
        if (_tool is DrawTool.Brush or DrawTool.Eraser || sel?.Kind == LayerKind.Brush && _tool == DrawTool.Select)
        {
            BrushProps(sel?.Kind == LayerKind.Brush ? sel : null);
            return;
        }
        if (target == null)
        {
            _drawProps.Children.Add(U.Caption(sel != null ? $"{sel.Name} is selected. Its settings are in the {(sel.Kind == LayerKind.Background ? "Background" : sel.Kind == LayerKind.MagicEraser ? "Magic Eraser" : "Layers")} panel." : "Pick a tool above, or click a layer on the picture to select it."));
            return;
        }
        _drawProps.Children.Add(Heading(isLayer ? target.Name : target.Kind switch { LayerKind.Text => "New text", LayerKind.Line => "New line", _ => "New shape" }));
        if (!isLayer) _drawProps.Children.Add(U.Caption(target.Kind switch
        {
            LayerKind.Text => "Click on the picture to add text with these settings.",
            LayerKind.Line => "Drag on the picture to draw a line. Shift keeps it straight.",
            _ => "Drag on the picture to draw the shape, or click for a standard size. Shift keeps it square.",
        }));
        switch (target.Kind)
        {
            case LayerKind.Text: TextProps(target); break;
            case LayerKind.Line: LineProps(target); break;
            case LayerKind.Shape: ShapeProps(target); break;
            case LayerKind.Image:
                _drawProps.Children.Add(U.Caption("A picture layer (added or merged). Move, resize, rotate or change its opacity; drag it outside the picture and choose Whole canvas to keep it when saving."));
                break;
        }
        if (isLayer)
        {
            if (target.CanRotate) PropSlider("Rotation", -180, 180, target.Rotation, (l, v) => l.Rotation = (float)Math.Round(v), "0°");
            PropSlider("Opacity", 0, 100, target.Opacity * 100, (l, v) => l.Opacity = (float)(v / 100), "0'%'");
            if (target.Kind != LayerKind.Line)
            {
                PropSlider("Position across", 0, 100, target.X * 100, (l, v) => LayerGeometry.Translate(l, (float)(v / 100) - l.X, 0), "0'%'");
                PropSlider("Position down", 0, 100, target.Y * 100, (l, v) => LayerGeometry.Translate(l, 0, (float)(v / 100) - l.Y), "0'%'");
            }
        }
    }

    Slider PropSlider(string label, double min, double max, double value, Action<EditLayer, double> set, string fmt = "0", StackPanel? into = null)
    {
        var v = new TextBlock { FontSize = 12, Opacity = 0.7, Width = 46, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var s = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 200 };
        Avalonia.Automation.AutomationProperties.SetName(s, label);
        void Show() => v.Text = s.Value.ToString(fmt);
        s.ValueChanged += (_, _) => { Show(); if (!_layerSyncing) SetProp(l => set(l, s.Value), live: true); };
        Show();
        (into ?? _drawProps).Children.Add(U.Col(0, U.Text(label, 12), U.Row(4, s, v)));
        return s;
    }

    ColorField PropColor(string label, string value, Action<EditLayer, string> set, bool allowNone = false, StackPanel? into = null)
    {
        var f = new ColorField(value, allowNone, label);
        f.Changed += v => SetProp(l => set(l, v), live: true);
        (into ?? _drawProps).Children.Add(U.Row(8, new TextBlock { Text = label, FontSize = 12, Width = 90, VerticalAlignment = VerticalAlignment.Center }, f));
        return f;
    }

    ComboBox PropCombo<T>(string label, T value, Action<EditLayer, T> set, Func<T, string>? name = null) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        var names = values.Select(x => name?.Invoke(x) ?? Spaced(x.ToString())).ToArray();
        var cb = U.Combo(names, names[Array.IndexOf(values, value)]);
        cb.MinWidth = 150;
        Avalonia.Automation.AutomationProperties.SetName(cb, label);
        cb.SelectionChanged += (_, _) => { if (!_layerSyncing && cb.SelectedIndex >= 0) SetProp(l => set(l, values[cb.SelectedIndex])); };
        _drawProps.Children.Add(U.Row(8, new TextBlock { Text = label, FontSize = 12, Width = 90, VerticalAlignment = VerticalAlignment.Center }, cb));
        return cb;
    }

    static string Spaced(string s) => string.Concat(s.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLower(c) : c.ToString()));

    ToggleButton PropToggle(MaterialIconKind icon, string tip, bool value, Action<EditLayer, bool> set)
    {
        var b = new ToggleButton { Content = U.Icon(icon, 16), IsChecked = value, Padding = new Thickness(7, 4) };
        ToolTip.SetTip(b, tip);
        Avalonia.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => SetProp(l => set(l, b.IsChecked == true));
        return b;
    }

    void TextProps(EditLayer t)
    {
        var box = new TextBox { Text = t.Text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 54, Width = 280, FontSize = 13 };
        Avalonia.Automation.AutomationProperties.SetName(box, "Text");
        box.TextChanged += (_, _) => { if (!_layerSyncing) SetProp(l => l.Text = box.Text ?? "", live: true); };
        _drawProps.Children.Add(box);
        string[] families;
        try { families = SKFontManager.Default.FontFamilies.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray(); }
        catch { families = new[] { t.FontFamily }; }
        if (!families.Contains(t.FontFamily, StringComparer.OrdinalIgnoreCase)) families = families.Prepend(t.FontFamily).ToArray();
        var font = U.Combo(families, families.First(f => f.Equals(t.FontFamily, StringComparison.OrdinalIgnoreCase)));
        font.Width = 190;
        Avalonia.Automation.AutomationProperties.SetName(font, "Font");
        font.SelectionChanged += (_, _) => { if (!_layerSyncing && font.SelectedItem is string f) SetProp(l => l.FontFamily = f); };
        _drawProps.Children.Add(U.Row(8, new TextBlock { Text = "Font", FontSize = 12, Width = 90, VerticalAlignment = VerticalAlignment.Center }, font));
        PropSlider("Size", 0.5, 30, t.FontSize * 100, (l, v) => l.FontSize = (float)(v / 100), "0.0'%'");
        PropColor("Colour", t.Color, (l, v) => l.Color = v);
        var style = U.Row(4,
            PropToggle(MaterialIconKind.FormatBold, "Bold", t.Bold, (l, v) => l.Bold = v),
            PropToggle(MaterialIconKind.FormatItalic, "Italic", t.Italic, (l, v) => l.Italic = v),
            PropToggle(MaterialIconKind.FormatUnderline, "Underline", t.Underline, (l, v) => l.Underline = v),
            new Border { Width = 8 },
            AlignButton(MaterialIconKind.FormatAlignLeft, "Align left", TextAlign.Left, t),
            AlignButton(MaterialIconKind.FormatAlignCenter, "Align centre", TextAlign.Center, t),
            AlignButton(MaterialIconKind.FormatAlignRight, "Align right", TextAlign.Right, t));
        _drawProps.Children.Add(style);
        PropColor("Background", t.BackgroundColor, (l, v) => l.BackgroundColor = v, allowNone: true);
        PropColor("Outline", t.StrokeColor, (l, v) => l.StrokeColor = v);
        PropSlider("Outline width", 0, 1.5, t.StrokeWidth * 100, (l, v) => l.StrokeWidth = (float)(v / 100), "0.00'%'");
        PropSlider("Letter spacing", -0.2, 1, t.LetterSpacing, (l, v) => l.LetterSpacing = (float)v, "0.00");
        PropSlider("Line spacing", 0.8, 3, t.LineSpacing, (l, v) => l.LineSpacing = (float)v, "0.0");
    }

    ToggleButton AlignButton(MaterialIconKind icon, string tip, TextAlign a, EditLayer t)
    {
        var b = new ToggleButton { Content = U.Icon(icon, 16), IsChecked = t.Align == a, Padding = new Thickness(7, 4) };
        ToolTip.SetTip(b, tip);
        Avalonia.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => { SetProp(l => l.Align = a); RebuildProps(); };
        return b;
    }

    void LineProps(EditLayer t)
    {
        PropColor("Colour", t.Color, (l, v) => l.Color = v);
        PropSlider("Thickness", 0.1, 5, t.StrokeWidth * 100, (l, v) => l.StrokeWidth = (float)(v / 100), "0.0'%'");
        PropCombo("Style", t.LineStyle, (l, v) => l.LineStyle = v);
        PropCombo("Start", t.StartCap, (l, v) => l.StartCap = v);
        PropCombo("End", t.EndCap, (l, v) => l.EndCap = v);
        if (Selected == null) PropSlider("Opacity", 0, 100, t.Opacity * 100, (l, v) => l.Opacity = (float)(v / 100), "0'%'");
    }

    void ShapeProps(EditLayer t)
    {
        PropCombo("Shape", t.Shape, (l, v) => { l.Shape = v; if (_selId == null) _defShape.Shape = v; });
        var fill = new CheckBox { Content = "Fill", IsChecked = t.Filled };
        fill.Click += (_, _) => SetProp(l => l.Filled = fill.IsChecked == true);
        _drawProps.Children.Add(fill);
        PropColor("Fill colour", t.Color, (l, v) => l.Color = v);
        PropSlider("Fill opacity", 0, 100, t.FillOpacity * 100, (l, v) => l.FillOpacity = (float)(v / 100), "0'%'");
        PropColor("Outline colour", t.StrokeColor, (l, v) => l.StrokeColor = v);
        PropSlider("Outline thickness", 0, 4, t.StrokeWidth * 100, (l, v) => l.StrokeWidth = (float)(v / 100), "0.0'%'");
        PropSlider("Outline opacity", 0, 100, t.StrokeOpacity * 100, (l, v) => l.StrokeOpacity = (float)(v / 100), "0'%'");
        if (t.Shape is ShapeKind.Polygon or ShapeKind.Star) PropSlider("Sides / points", 3, 12, t.Sides, (l, v) => l.Sides = (int)Math.Round(v), "0");
        if (t.Shape is ShapeKind.RoundedRectangle or ShapeKind.SpeechBubble) PropSlider("Corner", 0, 50, t.Corner * 100, (l, v) => l.Corner = (float)(v / 100), "0'%'");
        if (Selected != null)
        {
            PropSlider("Width", 1, 100, t.W * 100, (l, v) => l.W = (float)(v / 100), "0'%'");
            PropSlider("Height", 1, 100, t.H * 100, (l, v) => l.H = (float)(v / 100), "0'%'");
        }
    }

    void BrushProps(EditLayer? layer)
    {
        _drawProps.Children.Add(Heading(_tool == DrawTool.Eraser ? "Eraser" : "Brush"));
        _drawProps.Children.Add(U.Caption(_tool == DrawTool.Eraser
            ? "Rubs out paint on the selected brush layer only; the picture and other layers are not touched."
            : layer != null ? $"Strokes go on {layer.Name}. Pick another layer, or press New brush layer, to keep strokes apart." : "Draw on the picture. Strokes go on a new brush layer."));
        if (_tool != DrawTool.Eraser)
        {
            var types = Enum.GetValues<BrushType>();
            var cb = U.Combo(types.Select(x => x.ToString()).ToArray(), _defBrush.Type.ToString());
            Avalonia.Automation.AutomationProperties.SetName(cb, "Brush type");
            cb.SelectionChanged += (_, _) => { if (cb.SelectedIndex >= 0) _defBrush.Type = types[cb.SelectedIndex]; };
            _drawProps.Children.Add(U.Row(8, new TextBlock { Text = "Type", FontSize = 12, Width = 90, VerticalAlignment = VerticalAlignment.Center }, cb));
            var col = new ColorField(_defBrush.Color, false, "Brush colour");
            col.Changed += v => _defBrush.Color = v;
            _drawProps.Children.Add(U.Row(8, new TextBlock { Text = "Colour", FontSize = 12, Width = 90, VerticalAlignment = VerticalAlignment.Center }, col));
        }
        BrushSlider("Size", 0.2, 15, _defBrush.Size * 100, v => _defBrush.Size = (float)(v / 100), "0.0'%'");
        BrushSlider("Opacity", 1, 100, _defBrush.Opacity * 100, v => _defBrush.Opacity = (float)(v / 100), "0'%'");
        BrushSlider("Hardness", 0, 100, _defBrush.Hardness * 100, v => _defBrush.Hardness = (float)(v / 100), "0'%'");
        _drawProps.Children.Add(U.Btn("New brush layer", () =>
        {
            var d = EditDoc();
            var l = d.Add(new EditLayer { Kind = LayerKind.Brush, Name = d.UniqueName("Brush") });
            _selId = l.Id; PushDoc(d); RebuildProps();
        }, MaterialIconKind.LayersPlus));
        if (layer != null) PropSlider("Layer opacity", 0, 100, layer.Opacity * 100, (l, v) => l.Opacity = (float)(v / 100), "0'%'");
        _drawProps.Children.Add(U.Caption("Undo (Ctrl+Z) takes back one stroke at a time; Redo (Ctrl+Y) brings it back."));
    }

    void BrushSlider(string label, double min, double max, double value, Action<double> set, string fmt, StackPanel? into = null, string? name = null)
    {
        var v = new TextBlock { FontSize = 12, Opacity = 0.7, Width = 46, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var s = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 200 };
        Avalonia.Automation.AutomationProperties.SetName(s, name ?? label);
        s.ValueChanged += (_, _) => { v.Text = s.Value.ToString(fmt); set(s.Value); UpdateCursor(); };
        v.Text = s.Value.ToString(fmt);
        (into ?? _drawProps).Children.Add(U.Col(0, U.Text(label, 12), U.Row(4, s, v)));
    }

    // ------------------------------------------------------------------ Layers panel

    Control LayersPanel()
    {
        _layerList = U.Col(2);
        _layerOpacity = new Slider { Minimum = 0, Maximum = 100, Width = 150 };
        Avalonia.Automation.AutomationProperties.SetName(_layerOpacity, "Layer opacity");
        _layerOpacity.ValueChanged += (_, _) => { if (!_layerSyncing) ChangeSelected(l => l.Opacity = (float)(_layerOpacity.Value / 100), live: true); };
        var actions = U.Wrap(
            U.IconButton(MaterialIconKind.ArrowUp, "Move layer up", () => MoveSelected(1)),
            U.IconButton(MaterialIconKind.ArrowDown, "Move layer down", () => MoveSelected(-1)),
            U.IconButton(MaterialIconKind.ContentDuplicate, "Duplicate layer", DuplicateSelected),
            U.IconButton(MaterialIconKind.RenameOutline, "Rename layer", () => StartRename(_selId)),
            U.IconButton(MaterialIconKind.ArrowCollapseDown, "Merge down (into one picture layer)", () => _ = MergeDown()),
            U.IconButton(MaterialIconKind.DeleteOutline, "Delete layer", DeleteSelected));
        foreach (var c in actions.Children) c.Margin = new Thickness(0, 0, 2, 2);
        var panel = new DockPanel { Width = 250, Margin = new Thickness(12, 0, 0, 0) };
        var head = U.Col(6, Heading("Layers"), actions, U.Row(6, U.Text("Opacity", 12), _layerOpacity));
        DockPanel.SetDock(head, Avalonia.Controls.Dock.Top);
        panel.Children.Add(head);
        var foot = U.Caption("Layers stay editable until you save, copy or merge. The original picture file is never changed.");
        foot.Margin = new Thickness(0, 6, 0, 0);
        DockPanel.SetDock(foot, Avalonia.Controls.Dock.Bottom);
        panel.Children.Add(foot);
        panel.Children.Add(new ScrollViewer { Content = _layerList, Margin = new Thickness(0, 8, 0, 0) });
        RefreshLayers(force: true);
        return panel;
    }

    void RefreshLayers(bool force = false)
    {
        if (_layerList == null || (Dragging && !force)) return;
        var doc = Doc;
        var key = _docCacheJson + "|" + string.Join(",", _sel);
        if (!force && key == _layerListKey) return;
        _layerListKey = key;
        _layerList.Children.Clear();
        _sel.RemoveAll(id => doc.Find(id) == null);
        int tw = 44, th = Math.Max(20, (int)(44.0 * PreviewHeight / Math.Max(1, PreviewWidth)));
        th = Math.Min(th, 44);
        for (var i = doc.Layers.Count - 1; i >= 0; i--) _layerList.Children.Add(LayerRow(doc, doc.Layers[i], tw, th));
        // the picture itself, always at the bottom
        var pic = new Border
        {
            Padding = new Thickness(6), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 2, 0, 0),
            Background = new SolidColorBrush(Color.FromArgb(0x14, 0x80, 0x80, 0x80)),
            Child = U.Row(8, U.Icon(MaterialIconKind.ImageOutline, 20), U.Col(0, U.Text("Picture", 13), U.Caption("Original, untouched")), U.Icon(MaterialIconKind.LockOutline, 14).Also(x => x.Opacity = 0.6)),
        };
        _layerList.Children.Add(pic);
        _layerSyncing = true;
        var sel = Selected;
        _layerOpacity.IsEnabled = sel is { Locked: false };
        _layerOpacity.Value = (sel?.Opacity ?? 1) * 100;
        _layerSyncing = false;
    }

    Control LayerRow(LayerDoc doc, EditLayer l, int tw, int th)
    {
        Bitmap? thumb = null;
        try
        {
            // an added picture shows itself (it may sit outside the picture area)
            if (l.Kind == LayerKind.Image && LayerRenderer.Decoded(doc, l.PatchAsset ?? "") is { } own)
            {
                var k = Math.Min(1f, Math.Min(tw * 2f / own.Width, th * 2f / own.Height));
                using var small = own.Resize(new SKImageInfo(Math.Max(1, (int)(own.Width * k)), Math.Max(1, (int)(own.Height * k))), SKFilterQuality.Medium);
                thumb = ToAvalonia(small ?? own);
            }
            else { using var b = LayerRenderer.RenderAlone(l, doc, tw * 2, th * 2); thumb = ToAvalonia(b); }
        }
        catch (Exception ex) { Log.Error("layer thumb", ex); }
        var name = new TextBlock { Text = l.Name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Width = 100 };
        var kind = new TextBlock { Text = KindName(l), FontSize = 11, Opacity = 0.6 };
        var eye = U.IconButton(l.Visible ? MaterialIconKind.EyeOutline : MaterialIconKind.EyeOffOutline, l.Visible ? "Hide " + l.Name : "Show " + l.Name, () => ToggleLayer(l.Id, x => x.Visible = !x.Visible), 16);
        var lck = U.IconButton(l.Locked ? MaterialIconKind.LockOutline : MaterialIconKind.LockOpenVariantOutline, l.Locked ? "Unlock " + l.Name : "Lock " + l.Name, () => ToggleLayer(l.Id, x => x.Locked = !x.Locked, allowLocked: true), 16);
        var thumbBox = new Border
        {
            Width = tw, Height = th, CornerRadius = new CornerRadius(3), ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)),
            Child = new Image { Source = thumb, Stretch = Stretch.Uniform },
        };
        var row = new Border
        {
            Padding = new Thickness(6, 4), CornerRadius = new CornerRadius(6),
            Background = _sel.Contains(l.Id) ? new SolidColorBrush(Color.FromArgb(0x40, 0x1E, 0x88, 0xE5)) : Brushes.Transparent,
            Child = U.Row(6, thumbBox, U.Col(0, name, kind), eye, lck),
            Opacity = l.Visible ? 1 : 0.55,
            Tag = l.Id,
        };
        Avalonia.Automation.AutomationProperties.SetName(row, "Layer " + l.Name);
        row.PointerPressed += (_, e) =>
        {
            if (e.Source is Visual v && v.FindAncestorOfType<Button>(true) != null) return;
            if (e.ClickCount == 2) { StartRename(l.Id); return; }
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) ToggleSelect(l.Id);
            else Select(l.Id);
        };
        return row;
    }

    static string KindName(EditLayer l) => l.Kind switch
    {
        LayerKind.Text => "Text", LayerKind.Brush => $"Brush · {l.Strokes.Count} stroke{(l.Strokes.Count == 1 ? "" : "s")}",
        LayerKind.Line => "Line", LayerKind.Shape => Spaced(l.Shape.ToString()),
        LayerKind.Background => "Background · " + (l.Mode == BackgroundMode.Remove ? "removed" : l.Mode == BackgroundMode.Blur ? "blurred" : "colour"),
        LayerKind.MagicEraser => "Magic Eraser", LayerKind.Image => "Picture", _ => "",
    } + (l.Locked ? " · locked" : "");

    void ToggleLayer(string id, Action<EditLayer> change, bool allowLocked = false)
    {
        var d = EditDoc();
        var l = d.Find(id);
        if (l == null || (l.Locked && !allowLocked)) return;
        change(l);
        PushDoc(d);
        RebuildProps();
    }

    public void MoveSelected(int delta)
    {
        if (_selId == null) return;
        var d = EditDoc();
        if (d.Move(_selId, delta)) PushDoc(d);
    }

    public void DuplicateSelected()
    {
        if (_sel.Count == 0) return;
        var d = EditDoc();
        var copies = _sel.ToList().Select(id => d.Duplicate(id)).Where(c => c != null).Select(c => c!.Id).ToList();
        if (copies.Count == 0) return;
        PushDoc(d);
        SelectMany(copies);
    }

    public void DeleteSelected()
    {
        if (_sel.Count == 0) return;
        var d = EditDoc();
        var victims = SelectedLayers(d).ToList();
        if (victims.Count == 0) return;
        var locked = victims.Where(l => l.Locked).ToList();
        if (locked.Count == victims.Count) { Toast.Show(victims.Count == 1 ? "That layer is locked. Unlock it first." : "Those layers are locked. Unlock them first."); return; }
        foreach (var l in victims.Except(locked)) d.Remove(l.Id);
        _sel.Clear();
        _sel.AddRange(locked.Select(l => l.Id));
        PushDoc(d);
        RebuildProps();
        if (locked.Count > 0) Toast.Show("Locked layers were kept.");
    }

    public void RenameLayer(string id, string name)
    {
        name = name.Trim();
        if (name.Length == 0) return;
        ToggleLayer(id, l => l.Name = name, allowLocked: true);
    }

    void StartRename(string? id)
    {
        if (id == null) return;
        var l = Doc.Find(id);
        if (l == null) return;
        var box = new TextBox { Text = l.Name, Width = 200, FontSize = 13 };
        Avalonia.Automation.AutomationProperties.SetName(box, "Layer name");
        var fly = new Flyout { Content = U.Col(6, U.Text("Rename layer", 12), box) };
        var done = false;
        void Finish() { if (done) return; done = true; RenameLayer(id, box.Text ?? ""); fly.Hide(); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Finish(); else if (e.Key == Key.Escape) { done = true; fly.Hide(); } };
        fly.Closed += (_, _) => Finish();
        var anchor = _layerList.Children.OfType<Border>().FirstOrDefault(b => (b.Tag as string) == id) ?? (Control)_layerList;
        fly.ShowAt(anchor);
        Dispatcher.UIThread.Post(() => { box.Focus(); box.SelectAll(); }, DispatcherPriority.Background);
    }

    /// <summary>Merges the selected layer with the one below into one picture layer (at full output size).</summary>
    public async Task MergeDown()
    {
        if (_selId == null) return;
        Commit();
        var d = EditDoc();
        var i = d.Layers.FindIndex(l => l.Id == _selId);
        if (i <= 0) { Toast.Show("There's no layer below to merge into."); return; }
        var top = d.Layers[i]; var below = d.Layers[i - 1];
        if (top.Kind == LayerKind.Background || below.Kind == LayerKind.Background)
        { Toast.Show("Background layers change the picture itself, so they can't be merged. Merge drawn layers instead."); return; }
        if (top.Locked || below.Locked) { Toast.Show("Unlock both layers to merge them."); return; }
        var size = ImageEdit.OutputSize(_live with { ResizeW = null, ResizeH = null }, _fullW, _fullH);
        var png = await Task.Run(() =>
        {
            using var bmp = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var c = new SKCanvas(bmp))
            {
                c.Clear(SKColors.Transparent);
                foreach (var l in new[] { below, top }) if (l.Visible) LayerRenderer.DrawLayer(c, l, d, size.Width, size.Height);
            }
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        });
        var merged = new EditLayer { Kind = LayerKind.Image, Name = below.Name + " + " + top.Name, X = 0.5f, Y = 0.5f, W = 1, H = 1, PatchAsset = d.AddAsset(png) };
        d.Layers[i - 1] = merged;
        d.Layers.RemoveAt(i);
        _selId = merged.Id;
        PushDoc(d);
        RebuildProps();
    }

    // ------------------------------------------------------------------ canvas: selection handles

    (int W, int H) PreviewSize() => (PreviewWidth, PreviewHeight);

    SKPoint ToPx(Point p)
    {
        var a = ImageArea(); var (w, h) = PreviewSize();
        if (a.Width <= 0) return default;
        return new SKPoint((float)((p.X - a.X) / a.Width * w), (float)((p.Y - a.Y) / a.Height * h));
    }

    Point ToScreen(SKPoint px)
    {
        var a = ImageArea(); var (w, h) = PreviewSize();
        return new Point(a.X + px.X / w * a.Width, a.Y + px.Y / h * a.Height);
    }

    /// <summary>The selected layer's handles in screen coordinates.</summary>
    public Dictionary<string, Point> Handles()
    {
        var o = new Dictionary<string, Point>();
        if (Selected is not { IsElement: true, Visible: true } l) return o;
        var (w, h) = PreviewSize();
        if (l.Kind == LayerKind.Line)
        {
            o["p1"] = ToScreen(new SKPoint(l.X1 * w, l.Y1 * h));
            o["p2"] = ToScreen(new SKPoint(l.X2 * w, l.Y2 * h));
            return o;
        }
        if (LayerGeometry.Bounds(l, w, h) is not { } r) return o;
        var m = SKMatrix.CreateRotationDegrees(l.Rotation, r.MidX, r.MidY);
        o["tl"] = ToScreen(m.MapPoint(r.Left, r.Top));
        o["tr"] = ToScreen(m.MapPoint(r.Right, r.Top));
        o["br"] = ToScreen(m.MapPoint(r.Right, r.Bottom));
        o["bl"] = ToScreen(m.MapPoint(r.Left, r.Bottom));
        if (l.CanRotate)
        {
            var top = ToScreen(m.MapPoint(r.MidX, r.Top));
            var c = ToScreen(m.MapPoint(r.MidX, r.MidY));
            var dx = top.X - c.X; var dy = top.Y - c.Y; var len = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            o["rot"] = new Point(top.X + dx / len * 26, top.Y + dy / len * 26);
        }
        return o;
    }

    void DrawLayerOverlay()
    {
        if (!_layerOverlay.IsVisible) return;
        var keep = new List<Control> { _cursorRing, _cursorRing2, _marquee };
        _layerOverlay.Children.Clear();
        if (_tab == TabDraw && _sel.Count > 1 && _image.Source != null)
        {
            // several selected: an outline round each, and a box round them all
            var accent = new SolidColorBrush(Color.FromRgb(0x1E, 0x88, 0xE5));
            SKRect? all = null;
            foreach (var sl in SelectedLayers(Doc))
            {
                if (Box(sl) is not { } b) continue;
                all = all is { } a ? SKRect.Union(a, b) : b;
                var p0 = ToScreen(new SKPoint(b.Left, b.Top)); var p1 = ToScreen(new SKPoint(b.Right, b.Bottom));
                var r = new Rectangle { Width = p1.X - p0.X, Height = p1.Y - p0.Y, Stroke = accent, StrokeThickness = 1, IsHitTestVisible = false };
                Canvas.SetLeft(r, p0.X); Canvas.SetTop(r, p0.Y);
                _layerOverlay.Children.Add(r);
            }
            if (all is { } g)
            {
                var p0 = ToScreen(new SKPoint(g.Left, g.Top)); var p1 = ToScreen(new SKPoint(g.Right, g.Bottom));
                var r = new Rectangle { Width = p1.X - p0.X + 8, Height = p1.Y - p0.Y + 8, Stroke = accent, StrokeThickness = 1.5, StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 3 }, IsHitTestVisible = false };
                Canvas.SetLeft(r, p0.X - 4); Canvas.SetTop(r, p0.Y - 4);
                _layerOverlay.Children.Add(r);
            }
        }
        else if (_tab == TabDraw && Selected is { IsElement: true, Visible: true } l && _image.Source != null)
        {
            var hs = Handles();
            var accent = new SolidColorBrush(Color.FromRgb(0x1E, 0x88, 0xE5));
            if (l.Kind != LayerKind.Line && hs.Count >= 4)
            {
                var poly = new Polygon { Points = new[] { hs["tl"], hs["tr"], hs["br"], hs["bl"] }, Stroke = accent, StrokeThickness = 1.5, StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 3 }, IsHitTestVisible = false };
                _layerOverlay.Children.Add(poly);
                if (hs.TryGetValue("rot", out var rp))
                {
                    var mid = new Point((hs["tl"].X + hs["tr"].X) / 2, (hs["tl"].Y + hs["tr"].Y) / 2);
                    _layerOverlay.Children.Add(new Line { StartPoint = mid, EndPoint = rp, Stroke = accent, StrokeThickness = 1.5, IsHitTestVisible = false });
                }
            }
            foreach (var (k, p) in hs)
            {
                var round = k is "rot" or "p1" or "p2";
                var size = 12.0;
                Control dot = round
                    ? new Ellipse { Width = size, Height = size, Fill = Brushes.White, Stroke = accent, StrokeThickness = 2, IsHitTestVisible = false }
                    : new Rectangle { Width = size, Height = size, Fill = Brushes.White, Stroke = accent, StrokeThickness = 2, IsHitTestVisible = false };
                Canvas.SetLeft(dot, p.X - size / 2); Canvas.SetTop(dot, p.Y - size / 2);
                _layerOverlay.Children.Add(dot);
            }
        }
        foreach (var k in keep) _layerOverlay.Children.Add(k);
    }

    string? HandleAt(Point p)
    {
        foreach (var (k, hp) in Handles())
            if (Math.Abs(hp.X - p.X) <= 9 && Math.Abs(hp.Y - p.Y) <= 9) return k;
        return null;
    }

    EditLayer? HitLayer(SKPoint px)
    {
        var (w, h) = PreviewSize();
        var d = Doc;
        for (var i = d.Layers.Count - 1; i >= 0; i--)
        {
            var l = d.Layers[i];
            if (!l.IsElement || !l.Visible || l.Locked) continue;
            if (l.Kind == LayerKind.Brush && !BrushHit(l, px, w, h)) continue;
            if (l.Kind != LayerKind.Brush && !LayerGeometry.Hit(l, w, h, px.X, px.Y, 4)) continue;
            return l;
        }
        return null;
    }

    static bool BrushHit(EditLayer l, SKPoint px, int w, int h)
    {
        foreach (var s in l.Strokes)
        {
            if (s.Eraser) continue;
            var r = Math.Max(5, s.Size * w / 2 + 3);
            for (var i = 0; i + 1 < s.Points.Count; i += 2)
                if (SKPoint.Distance(px, new SKPoint(s.Points[i] * w, s.Points[i + 1] * h)) <= r) return true;
        }
        return false;
    }

    void UpdateCursor(Point? at = null)
    {
        var brushSize = _tool switch
        {
            DrawTool.Brush or DrawTool.Eraser when _tab == TabDraw => _defBrush.Size,
            DrawTool.Mask when _tab == TabBackground => _maskSize,
            DrawTool.Magic when _tab == TabEraser => _eraseSize,
            _ => 0f,
        };
        _layerOverlay.Cursor = new Cursor(brushSize > 0 ? StandardCursorType.None : _tool switch
        {
            DrawTool.Text => StandardCursorType.Ibeam,
            DrawTool.Line or DrawTool.Shape => StandardCursorType.Cross,
            _ => StandardCursorType.Arrow,
        });
        if (brushSize <= 0 || _image.Source == null) { _cursorRing.IsVisible = _cursorRing2.IsVisible = false; return; }
        var a = ImageArea();
        var (w, h) = PreviewSize();
        // sizes are fractions of the width (brush) or of the longest side (masks)
        var px = _tool is DrawTool.Brush or DrawTool.Eraser ? brushSize * w : brushSize * 2 * Math.Max(w, h);
        var d = Math.Max(4, px * a.Width / w);
        _cursorRing.Width = _cursorRing.Height = d;
        _cursorRing2.Width = _cursorRing2.Height = d;
        if (at is { } p)
        {
            Canvas.SetLeft(_cursorRing, p.X - d / 2); Canvas.SetTop(_cursorRing, p.Y - d / 2);
            Canvas.SetLeft(_cursorRing2, p.X - d / 2); Canvas.SetTop(_cursorRing2, p.Y - d / 2);
            _cursorRing.IsVisible = _cursorRing2.IsVisible = true;
        }
    }

    // ------------------------------------------------------------------ canvas: pointer

    void WireLayerCanvas()
    {
        _layerOverlay.Children.Add(_cursorRing);
        _layerOverlay.Children.Add(_cursorRing2);
        _layerOverlay.PointerPressed += (_, e) =>
        {
            if (_image.Source == null || !e.GetCurrentPoint(_layerOverlay).Properties.IsLeftButtonPressed) return;
            var sp = e.GetPosition(_layerOverlay);
            if (PointerDown(sp, e.KeyModifiers)) { e.Pointer.Capture(_layerOverlay); e.Handled = true; }
        };
        _layerOverlay.PointerMoved += (_, e) =>
        {
            var sp = e.GetPosition(_layerOverlay);
            UpdateCursor(sp);
            if (Dragging) { PointerDrag(sp, e.KeyModifiers); e.Handled = true; }
        };
        _layerOverlay.PointerExited += (_, _) => { if (!Dragging) _cursorRing.IsVisible = _cursorRing2.IsVisible = false; };
        _layerOverlay.PointerReleased += (_, e) =>
        {
            if (!Dragging) return;
            e.Pointer.Capture(null);
            PointerUp(e.GetPosition(_layerOverlay), e.KeyModifiers);
            e.Handled = true;
        };
    }

    /// <summary>Starts a canvas action at a screen point. Returns true when a drag started.</summary>
    public bool PointerDown(Point sp, KeyModifiers mods = KeyModifiers.None)
    {
        var px = ToPx(sp);
        var (w, h) = PreviewSize();
        var f = new SKPoint(px.X / w, px.Y / h);
        _dragStartPx = _lastPx = px;
        switch (_tab == TabBackground ? DrawTool.Mask : _tab == TabEraser ? DrawTool.Magic : _tool)
        {
            case DrawTool.Mask:
            {
                if (_bgBusy) return false;
                _workMask = CurrentMask()?.Clone() ?? EmptyMask();
                _maskUndo.Push(_workMask.ToPng()); _maskRedo.Clear();
                _drag = "mask";
                MaskDab(f, f);
                return true;
            }
            case DrawTool.Magic:
            {
                if (Busy) { Toast.Show("Still rebuilding the last area…"); return false; }
                _eraseMask ??= EmptyMask();
                _eraseUndo.Push(_eraseMask.ToPng()); _eraseRedo.Clear();
                _drag = "magic";
                _eraseMask.Brush(new[] { f }, _eraseSize, _eraseHard, _eraseAdd, _eraseOpacity);
                Render();
                return true;
            }
            case DrawTool.Text:
            {
                Commit();
                var d = EditDoc();
                var l = _defText.Clone();
                l.Id = Guid.NewGuid().ToString("N")[..10];
                l.Name = d.UniqueName("Text");
                l.X = f.X; l.Y = f.Y; l.Rotation = 0; l.Opacity = _defText.Opacity;
                d.Add(l);
                _selId = l.Id;
                PushDoc(d);
                SetTool(DrawTool.Select);
                Dispatcher.UIThread.Post(() =>
                {
                    if (_drawProps.Children.OfType<TextBox>().FirstOrDefault() is { } tb) { tb.Focus(); tb.SelectAll(); }
                }, DispatcherPriority.Background);
                return false;
            }
            case DrawTool.Line:
            {
                Commit();
                _dragDoc = EditDoc();
                var l = _defLine.Clone();
                l.Id = Guid.NewGuid().ToString("N")[..10];
                l.Name = _dragDoc.UniqueName("Line");
                l.X1 = l.X2 = f.X; l.Y1 = l.Y2 = f.Y;
                _dragDoc.Add(l);
                _selId = l.Id;
                _drag = "new-line";
                return true;
            }
            case DrawTool.Shape:
            {
                Commit();
                _dragDoc = EditDoc();
                var l = _defShape.Clone();
                l.Id = Guid.NewGuid().ToString("N")[..10];
                l.Name = _dragDoc.UniqueName(Spaced(l.Shape.ToString()));
                l.X = f.X; l.Y = f.Y; l.W = l.H = 0.002f; l.Rotation = 0;
                _dragDoc.Add(l);
                _selId = l.Id;
                _drag = "new-shape";
                return true;
            }
            case DrawTool.Brush:
            case DrawTool.Eraser:
            {
                Commit();
                _dragDoc = EditDoc();
                var target = _selId != null ? _dragDoc.Find(_selId) : null;
                if (target is not { Kind: LayerKind.Brush, Locked: false, Visible: true })
                {
                    if (_tool == DrawTool.Eraser) { Toast.Show("Select a brush layer to erase from (in the Layers panel)."); _dragDoc = null; return false; }
                    target = _dragDoc.Add(new EditLayer { Kind = LayerKind.Brush, Name = _dragDoc.UniqueName("Brush") });
                    _selId = target.Id;
                }
                var s = _defBrush.Clone();
                s.Eraser = _tool == DrawTool.Eraser;
                s.Points = new List<float> { f.X, f.Y, f.X + 0.0001f, f.Y };
                target.Strokes.Add(s);
                _drag = "stroke";
                LiveDoc(_dragDoc);
                return true;
            }
            default:
            {
                var add = mods.HasFlag(KeyModifiers.Shift) || mods.HasFlag(KeyModifiers.Control);
                var handle = _sel.Count == 1 && !add ? HandleAt(sp) : null;
                if (handle == null)
                {
                    var hit = HitLayer(px);
                    if (hit == null)
                    {
                        // empty space: a selection box
                        if (!add && _sel.Count > 0) Select(null);
                        _marqueeStart = _marqueeEnd = sp;
                        _marqueeAdd = add;
                        _drag = "marquee";
                        return true;
                    }
                    if (add)
                    {
                        ToggleSelect(hit.Id);
                        if (!_sel.Contains(hit.Id)) return false;
                    }
                    else if (!_sel.Contains(hit.Id)) Select(hit.Id);
                    handle = "move";
                }
                Commit();
                _dragDoc = EditDoc();
                if (handle == "move")
                {
                    // every selected (unlocked) layer moves together
                    _dragOrigs = SelectedLayers(_dragDoc).Where(l => !l.Locked && l.IsElement).ToDictionary(l => l.Id, l => l.Clone());
                    if (_dragOrigs.Count == 0) { _dragDoc = null; _dragOrigs = null; return false; }
                }
                else
                {
                    _dragOrig = _dragDoc.Find(_selId!)?.Clone();
                    if (_dragOrig == null || _dragOrig.Locked) { _dragDoc = null; return false; }
                }
                _drag = handle;
                return true;
            }
        }
    }

    public void PointerDrag(Point sp, KeyModifiers mods = KeyModifiers.None)
    {
        var px = ToPx(sp);
        var (w, h) = PreviewSize();
        var f = new SKPoint(px.X / w, px.Y / h);
        var shift = mods.HasFlag(KeyModifiers.Shift);
        switch (_drag)
        {
            case "mask":
                MaskDab(new SKPoint(_lastPx.X / w, _lastPx.Y / h), f);
                break;
            case "magic":
                _eraseMask!.Brush(new[] { new SKPoint(_lastPx.X / w, _lastPx.Y / h), f }, _eraseSize, _eraseHard, _eraseAdd, _eraseOpacity);
                Render();
                break;
            case "stroke":
            {
                var l = _dragDoc!.Find(_selId!)!;
                var s = l.Strokes[^1];
                if (s.Points.Count == 4 && Math.Abs(s.Points[2] - s.Points[0] - 0.0001f) < 1e-6) s.Points.RemoveRange(2, 2);
                s.Points.Add(f.X); s.Points.Add(f.Y);
                LiveDoc(_dragDoc);
                break;
            }
            case "new-line":
            {
                var l = _dragDoc!.Find(_selId!)!;
                var end = f;
                if (shift) end = Snap45(new SKPoint(l.X1, l.Y1), f, w, h);
                l.X2 = end.X; l.Y2 = end.Y;
                LiveDoc(_dragDoc);
                break;
            }
            case "new-shape":
            {
                var l = _dragDoc!.Find(_selId!)!;
                float x0 = _dragStartPx.X / w, y0 = _dragStartPx.Y / h, x1 = f.X, y1 = f.Y;
                if (shift)
                {
                    var side = Math.Max(Math.Abs(x1 - x0) * w, Math.Abs(y1 - y0) * h);
                    x1 = x0 + Math.Sign(x1 - x0 == 0 ? 1 : x1 - x0) * side / w;
                    y1 = y0 + Math.Sign(y1 - y0 == 0 ? 1 : y1 - y0) * side / h;
                }
                l.X = (x0 + x1) / 2; l.Y = (y0 + y1) / 2;
                l.W = Math.Max(0.002f, Math.Abs(x1 - x0)); l.H = Math.Max(0.002f, Math.Abs(y1 - y0));
                LiveDoc(_dragDoc);
                break;
            }
            case "p1":
            case "p2":
            {
                var l = _dragDoc!.Find(_selId!)!;
                var other = _drag == "p1" ? new SKPoint(l.X2, l.Y2) : new SKPoint(l.X1, l.Y1);
                var p = shift ? Snap45(other, f, w, h) : f;
                if (_drag == "p1") { l.X1 = p.X; l.Y1 = p.Y; } else { l.X2 = p.X; l.Y2 = p.Y; }
                LiveDoc(_dragDoc);
                break;
            }
            case "move":
            {
                foreach (var (id, orig) in _dragOrigs!)
                {
                    var i = _dragDoc!.Layers.FindIndex(x => x.Id == id);
                    if (i < 0) continue;
                    var l = orig.Clone();
                    LayerGeometry.Translate(l, (px.X - _dragStartPx.X) / w, (px.Y - _dragStartPx.Y) / h);
                    _dragDoc.Layers[i] = l;
                }
                LiveDoc(_dragDoc!);
                break;
            }
            case "marquee":
            {
                _marqueeEnd = sp;
                var r = new Rect(_marqueeStart, _marqueeEnd).Normalize();
                Canvas.SetLeft(_marquee, r.X); Canvas.SetTop(_marquee, r.Y);
                _marquee.Width = r.Width; _marquee.Height = r.Height;
                _marquee.IsVisible = true;
                break;
            }
            case "rot":
            {
                var i = _dragDoc!.Layers.FindIndex(x => x.Id == _selId);
                var l = _dragOrig!.Clone();
                if (LayerGeometry.Bounds(l, w, h) is { } r)
                {
                    var ang = Math.Atan2(px.Y - r.MidY, px.X - r.MidX) * 180 / Math.PI + 90;
                    if (shift) ang = Math.Round(ang / 15) * 15;
                    ang = (ang + 540) % 360 - 180;
                    l.Rotation = (float)Math.Round(ang, 1);
                }
                _dragDoc.Layers[i] = l;
                LiveDoc(_dragDoc);
                break;
            }
            case "tl":
            case "tr":
            case "br":
            case "bl":
            {
                var i = _dragDoc!.Layers.FindIndex(x => x.Id == _selId);
                var l = _dragOrig!.Clone();
                if (LayerGeometry.Bounds(_dragOrig, w, h) is { } r && r.Width > 0 && r.Height > 0)
                {
                    // resize with the opposite corner fixed, in the layer's own (unrotated) frame
                    var rot = SKMatrix.CreateRotationDegrees(l.Rotation, r.MidX, r.MidY);
                    var unrot = SKMatrix.CreateRotationDegrees(-l.Rotation, r.MidX, r.MidY);
                    var opp = _drag switch { "tl" => new SKPoint(r.Right, r.Bottom), "tr" => new SKPoint(r.Left, r.Bottom), "br" => new SKPoint(r.Left, r.Top), _ => new SKPoint(r.Right, r.Top) };
                    var q = unrot.MapPoint(px);
                    float nw = Math.Max(4, Math.Abs(q.X - opp.X)), nh = Math.Max(4, Math.Abs(q.Y - opp.Y));
                    float sx = nw / r.Width, sy = nh / r.Height;
                    if (shift || l.Kind == LayerKind.Text) { var k = Math.Max(sx, sy); sx = sy = k; nw = r.Width * k; nh = r.Height * k; }
                    var dirX = Math.Sign(q.X - opp.X == 0 ? 1 : q.X - opp.X); var dirY = Math.Sign(q.Y - opp.Y == 0 ? 1 : q.Y - opp.Y);
                    var centreLocal = new SKPoint(opp.X + dirX * nw / 2, opp.Y + dirY * nh / 2);
                    var centre = rot.MapPoint(centreLocal);
                    LayerGeometry.Scale(l, sx, sy, w, h);
                    if (LayerGeometry.Bounds(l, w, h) is { } nr)
                        LayerGeometry.Translate(l, (centre.X - nr.MidX) / w, (centre.Y - nr.MidY) / h);
                }
                _dragDoc.Layers[i] = l;
                LiveDoc(_dragDoc);
                break;
            }
        }
        _lastPx = px;
    }

    public void PointerUp(Point sp, KeyModifiers mods = KeyModifiers.None)
    {
        var drag = _drag;
        if (drag is not ("mask" or "magic")) PointerDrag(sp, mods);
        _drag = null;
        if (drag == "marquee")
        {
            _marquee.IsVisible = false;
            var a = ToPx(_marqueeStart); var b = ToPx(_marqueeEnd);
            var box = new SKRect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
            if (box.Width > 3 || box.Height > 3)
            {
                var hits = Doc.Layers.Where(l => l.IsElement && l.Visible && !l.Locked && Box(l) is { } lb && lb.IntersectsWith(box)).Select(l => l.Id);
                SelectMany(_marqueeAdd ? _sel.Concat(hits).ToList() : hits.ToList());
            }
            DrawLayerOverlay();
            return;
        }
        var (w, h) = PreviewSize();
        switch (drag)
        {
            case "mask":
                CommitMask();
                break;
            case "magic":
                Render();
                if (_eraseOnRelease) _ = RunErase();
                break;
            case "new-shape":
            {
                var l = _dragDoc!.Find(_selId!)!;
                if (l.W * w < 6 && l.H * h < 6)
                {
                    // a click: a standard size
                    l.W = 0.22f; l.H = 0.22f * w / h;
                    if (l.Shape is ShapeKind.Rectangle or ShapeKind.RoundedRectangle or ShapeKind.Ellipse or ShapeKind.SpeechBubble or ShapeKind.Arrow) l.H *= 0.65f;
                }
                PushDoc(_dragDoc); SetTool(DrawTool.Select);
                break;
            }
            case "new-line":
            {
                var l = _dragDoc!.Find(_selId!)!;
                if (Math.Abs(l.X2 - l.X1) * w < 6 && Math.Abs(l.Y2 - l.Y1) * h < 6) { l.X2 = Math.Min(1, l.X1 + 0.2f); }
                PushDoc(_dragDoc); SetTool(DrawTool.Select);
                break;
            }
            case null:
                break;
            default:
                if (_dragDoc != null) PushDoc(_dragDoc);
                break;
        }
        _dragDoc = null; _dragOrig = null; _dragOrigs = null;
        RefreshLayers(force: true);
        if (drag is "stroke" or "new-shape" or "new-line") RebuildProps();
        else SyncPropValues();
        DrawLayerOverlay();
    }

    /// <summary>After a drag, the sliders show the new position / size / rotation.</summary>
    void SyncPropValues()
    {
        if (_tab == TabDraw && Selected is { IsElement: true }) RebuildProps();
    }

    static SKPoint Snap45(SKPoint a, SKPoint b, int w, int h)
    {
        double dx = (b.X - a.X) * w, dy = (b.Y - a.Y) * h;
        var len = Math.Sqrt(dx * dx + dy * dy);
        var ang = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
        return new SKPoint((float)(a.X + Math.Cos(ang) * len / w), (float)(a.Y + Math.Sin(ang) * len / h));
    }

    // ------------------------------------------------------------------ Background

    SelectionMask EmptyMask()
    {
        var (w, h) = PreviewSize();
        var (mw, mh) = SelectionMask.WorkingSize(w, h, 1024);
        return new SelectionMask(mw, mh);
    }

    /// <summary>The Background layer being worked on: the selected one, else the topmost.</summary>
    EditLayer? BackgroundLayer(LayerDoc? d = null)
    {
        d ??= Doc;
        if (_selId != null && d.Find(_selId) is { Kind: LayerKind.Background } s) return s;
        return d.Layers.LastOrDefault(l => l.Kind == LayerKind.Background);
    }

    /// <summary>The subject mask shown and brushed: the one being painted, else the Background layer's.</summary>
    SelectionMask? CurrentMask()
    {
        if (_workMask != null) return _workMask;
        if (BackgroundLayer() is { } l && _assets.TryGetValue(l.MaskAsset, out var png))
        {
            if (_maskCacheId == l.MaskAsset && _maskCache != null) return _maskCache;
            _maskCache = SelectionMask.FromPng(png); _maskCacheId = l.MaskAsset;
            return _maskCache;
        }
        return null;
    }
    SelectionMask? _maskCache; string? _maskCacheId;

    void MaskDab(SKPoint from, SKPoint to)
    {
        var addToSubject = _maskTargetSubject ? _maskAdd : !_maskAdd;
        _workMask!.Brush(new[] { from, to }, _maskSize, _maskHard, addToSubject);
        Render();
    }

    /// <summary>Stores the brushed mask in the Background layer (creating one when needed) as one undo step.</summary>
    void CommitMask()
    {
        if (_workMask == null) return;
        SetMask(_workMask);
        _workMask = null;
    }

    public void SetMask(SelectionMask m)
    {
        var d = EditDoc();
        var l = BackgroundLayer(d);
        var id = d.AddAsset(m.ToPng());
        if (l == null)
        {
            l = d.Add(new EditLayer { Kind = LayerKind.Background, Name = d.UniqueName("Background"), Mode = _bgMode, Color = _bgColor, Blur = _bgBlur, Feather = _bgFeather });
        }
        if (l.Locked) { Toast.Show("The background layer is locked. Unlock it first."); return; }
        l.MaskAsset = id;
        _selId = l.Id;
        PushDoc(d);
        _bgStatus.Text = $"Subject covers {m.Coverage():0%} of the picture.";
        SyncBackgroundControls();
    }

    string _bgColor = "#FFFFFFFF";
    float _bgBlur = 0.012f, _bgFeather = 0.3f;

    void ChangeBackground(Action<EditLayer> change, bool live = false)
    {
        var d = EditDoc();
        var l = BackgroundLayer(d);
        if (l == null || l.Locked) return;
        change(l);
        if (live) LiveDoc(d); else PushDoc(d);
    }

    /// <summary>The picture as it is just below the Background layer (for detection and edge refinement).</summary>
    SKBitmap BelowBackground()
    {
        var baseBmp = BasePreview(_live);
        var d = Doc;
        var l = BackgroundLayer(d);
        var idx = l == null ? d.Layers.FindLastIndex(x => x.Kind is LayerKind.Background or LayerKind.MagicEraser) + 1 : d.Layers.IndexOf(l);
        return idx <= 0 ? baseBmp.Copy() : LayerRenderer.Render(baseBmp, d, upTo: idx);
    }

    public double CurrentMaskCoverage => CurrentMask()?.Coverage() ?? 0;
    public string EraseStatusText => _eraseStatus.Text ?? "";
    /// <summary>The model that did the last subject detection (null = built-in).</summary>
    public string? LastSubjectModel { get; private set; }
    /// <summary>The model that did the last Magic Eraser removal (null = built-in).</summary>
    public string? LastEraseModel { get; private set; }

    public async Task DetectSubject(bool targetBackground = false)
    {
        if (_bgBusy) return;
        _bgBusy = true;
        _bgStatus.Text = "Looking for the subject…";
        try
        {
            using var pic = BelowBackground();
            var (w, h) = (pic.Width, pic.Height);
            var model = AppHost.Models.ModelFor(AiTask.SubjectDetection);
            string how;
            SelectionMask mask;
            if (model?.Path != null)
            {
                _bgStatus.Text = $"Looking for the subject with {model.Name}…";
                var outSide = Math.Min(1024, Math.Max(w, h));
                var (ow, oh) = w >= h ? (outSide, Math.Max(1, (int)Math.Round(outSide * h / (double)w))) : (Math.Max(1, (int)Math.Round(outSide * w / (double)h)), outSide);
                OnnxEngine.RunInfo? info = null;
                mask = await Task.Run(() => { var mm = OnnxEngine.Segment(model.Path, model.Name, pic, ow, oh, AppHost.Models.Config.Device, out var i); info = i; return mm; });
                how = $" Found by {model.Name} on {info!.Device} in {info.Time.TotalSeconds:0.0} s.";
                LastSubjectModel = model.Name;
            }
            else
            {
                mask = await Task.Run(() => SelectionMask.AutoSubject(pic, 320, Math.Min(1024, Math.Max(w, h))));
                how = "";
                LastSubjectModel = null;
            }
            _maskTargetSubject = !targetBackground;
            SetMask(mask);
            _bgStatus.Text = (targetBackground ? "Background selected" : "Subject selected") +
                $" ({mask.Coverage():0%} of the picture is subject).{how} Brush to fix any edges it missed.";
        }
        catch (Exception ex) { Log.Error("detect subject", ex); _bgStatus.Text = "Couldn't detect a subject: " + ex.Message; }
        finally { _bgBusy = false; Render(); }
    }

    public void InvertMask()
    {
        if (CurrentMask() is not { } m) { _bgStatus.Text = "Nothing selected yet. Press Detect subject or brush over the subject."; return; }
        SetMask(m.Inverted());
    }

    public async Task RefineMask()
    {
        if (CurrentMask() is not { } m || _bgBusy) return;
        _bgBusy = true;
        _bgStatus.Text = "Refining edges…";
        try
        {
            using var pic = BelowBackground();
            var refined = await Task.Run(() => m.RefinedWith(pic));
            SetMask(refined);
            _bgStatus.Text = "Edges refined against the picture.";
        }
        finally { _bgBusy = false; }
    }

    void MaskUndo(bool redo)
    {
        var from = redo ? _maskRedo : _maskUndo; var to = redo ? _maskUndo : _maskRedo;
        if (from.Count == 0) { if (redo) DoRedo(); else DoUndo(); return; }
        if (CurrentMask() is { } cur) to.Push(cur.ToPng());
        SetMask(SelectionMask.FromPng(from.Pop()));
    }

    Slider _bgBlurSlider = null!, _bgFeatherSlider = null!;
    ColorField _bgColorField = null!;
    RadioButton[] _bgModeButtons = null!;

    void SyncBackgroundControls()
    {
        if (_bgModeButtons == null) return;
        _layerSyncing = true;
        if (BackgroundLayer() is { } l)
        {
            _bgMode = l.Mode;
            _bgModeButtons[(int)l.Mode].IsChecked = true;
            _bgBlurSlider.Value = l.Blur * 1000;
            _bgFeatherSlider.Value = l.Feather * 100;
            _bgColorField.Value = l.Color;
        }
        _bgEffect.Children[1].IsVisible = _bgMode == BackgroundMode.Blur;
        _bgEffect.Children[2].IsVisible = _bgMode == BackgroundMode.Color;
        _layerSyncing = false;
    }

    Control BackgroundTab()
    {
        var p = U.Col(10);
        p.Children.Add(Heading("Select the subject"));
        p.Children.Add(U.Caption(AppHost.Models.ModelFor(AiTask.SubjectDetection) is { } sm
            ? $"Detection uses {sm.Name} (an ONNX model, run on this PC). Change it in Settings › AI Models. Brush over anything it misses."
            : "Detection works on the picture itself, offline (built-in, no AI model). It does best when the subject stands out from its surroundings; brush over anything it misses. An ONNX subject model can be chosen in Settings › AI Models."));
        var detect = U.Wrap(
            U.BtnAsync("Detect subject", () => DetectSubject(), MaterialIconKind.AccountBoxOutline, accent: true),
            U.BtnAsync("Select background", () => DetectSubject(targetBackground: true), MaterialIconKind.ImageFilterHdr),
            U.Btn("Invert", InvertMask, MaterialIconKind.InvertColors),
            U.Btn("Clear", () => SetMask(EmptyMask()), MaterialIconKind.SelectionOff));
        foreach (var c in detect.Children) c.Margin = new Thickness(0, 0, 6, 6);
        p.Children.Add(detect);
        _bgStatus = U.Caption("");
        p.Children.Add(_bgStatus);

        p.Children.Add(U.Separator());
        p.Children.Add(Heading("Selection brush"));
        var target = U.Combo(new[] { "Subject", "Background" }, "Subject");
        Avalonia.Automation.AutomationProperties.SetName(target, "Brush works on");
        target.SelectionChanged += (_, _) => { _maskTargetSubject = target.SelectedIndex == 0; Render(); };
        var add = new RadioButton { Content = "Add", IsChecked = true, GroupName = "maskop" };
        var sub = new RadioButton { Content = "Subtract", GroupName = "maskop" };
        add.IsCheckedChanged += (_, _) => _maskAdd = add.IsChecked == true;
        p.Children.Add(U.Row(8, U.Text("Brush works on", 12), target));
        p.Children.Add(U.Row(12, add, sub));
        BrushSlider("Brush size", 0.3, 12, _maskSize * 100, v => _maskSize = (float)(v / 100), "0.0'%'", p, "Selection brush size");
        BrushSlider("Hardness", 0, 100, _maskHard * 100, v => _maskHard = (float)(v / 100), "0'%'", p, "Selection brush hardness");
        var show = new CheckBox { Content = "Show the selection", IsChecked = true };
        show.Click += (_, _) => { _showMask = show.IsChecked == true; Render(); };
        var undoRow = U.Wrap(
            U.IconButton(MaterialIconKind.Undo, "Undo selection stroke", () => MaskUndo(false)),
            U.IconButton(MaterialIconKind.Redo, "Redo selection stroke", () => MaskUndo(true)),
            U.BtnAsync("Refine edges", RefineMask, MaterialIconKind.AutoFix));
        foreach (var c in undoRow.Children) c.Margin = new Thickness(0, 0, 6, 6);
        p.Children.Add(show);
        p.Children.Add(undoRow);
        p.Children.Add(U.Caption("Blue shows what the brush is working on. Refine edges snaps the selection to edges in the picture (good for hair and fur)."));

        p.Children.Add(U.Separator());
        p.Children.Add(Heading("Background"));
        var modes = new[] { ("Remove (transparent)", BackgroundMode.Remove), ("Blur", BackgroundMode.Blur), ("Colour", BackgroundMode.Color) };
        _bgModeButtons = modes.Select(m =>
        {
            var r = new RadioButton { Content = m.Item1, GroupName = "bgmode", IsChecked = m.Item2 == _bgMode };
            r.IsCheckedChanged += (_, _) =>
            {
                if (r.IsChecked != true || _layerSyncing) return;
                _bgMode = m.Item2;
                ChangeBackground(l => l.Mode = m.Item2);
                SyncBackgroundControls();
            };
            return r;
        }).ToArray();
        p.Children.Add(U.Col(4, _bgModeButtons));
        _bgEffect = U.Col(8);
        _bgEffect.Children.Add(new Border());
        var blurBox = U.Col(0);
        BrushSlider("Blur strength", 1, 50, _bgBlur * 1000, v => { _bgBlur = (float)(v / 1000); if (!_layerSyncing) ChangeBackground(l => l.Blur = _bgBlur, live: true); }, "0", blurBox);
        _bgBlurSlider = blurBox.GetLogicalDescendants<Slider>().First();
        _bgEffect.Children.Add(blurBox);
        _bgColorField = new ColorField(_bgColor, false, "Background colour");
        _bgColorField.Changed += v => { _bgColor = v; ChangeBackground(l => l.Color = v, live: true); };
        _bgEffect.Children.Add(U.Row(8, U.Text("Colour", 12), _bgColorField));
        p.Children.Add(_bgEffect);
        var featherBox = U.Col(0);
        BrushSlider("Edge softness", 0, 2, _bgFeather * 100, v => { _bgFeather = (float)(v / 100); if (!_layerSyncing) ChangeBackground(l => l.Feather = _bgFeather, live: true); }, "0.00'%'", featherBox);
        _bgFeatherSlider = featherBox.GetLogicalDescendants<Slider>().First();
        p.Children.Add(featherBox);
        p.Children.Add(U.Caption("The background is changed on its own layer: hide or delete the Background layer to get the picture back. Save as PNG to keep a transparent background."));
        SyncBackgroundControls();
        return p;
    }

    // ------------------------------------------------------------------ Magic Eraser

    Control EraserTab()
    {
        var p = U.Col(10);
        p.Children.Add(Heading("Magic Eraser"));
        p.Children.Add(U.Caption(AppHost.Models.ModelFor(AiTask.ObjectRemoval) is { } em
            ? $"Brush over something to remove and let go: {em.Name} (an ONNX inpainting model, run on this PC) rebuilds the area. Change it in Settings › AI Models."
            : "Brush over something to remove and let go: the area is rebuilt from the rest of the picture (built-in content-aware fill, offline). It works best on skies, walls, grass, water and other textures; large objects in front of detailed scenes may need a second pass. An ONNX inpainting model can be chosen in Settings › AI Models."));
        BrushSlider("Brush size", 0.3, 12, _eraseSize * 100, v => _eraseSize = (float)(v / 100), "0.0'%'", p, "Eraser brush size");
        BrushSlider("Hardness", 0, 100, _eraseHard * 100, v => _eraseHard = (float)(v / 100), "0'%'", p, "Eraser hardness");
        BrushSlider("Opacity", 10, 100, _eraseOpacity * 100, v => _eraseOpacity = (float)(v / 100), "0'%'", p, "Eraser opacity");
        var add = new RadioButton { Content = "Add to area", IsChecked = true, GroupName = "eraseop" };
        var sub = new RadioButton { Content = "Subtract", GroupName = "eraseop" };
        add.IsCheckedChanged += (_, _) => _eraseAdd = add.IsChecked == true;
        p.Children.Add(U.Row(12, add, sub));
        var auto = new CheckBox { Content = "Remove as soon as I let go", IsChecked = true };
        auto.Click += (_, _) => _eraseOnRelease = auto.IsChecked == true;
        p.Children.Add(auto);
        var row = U.Wrap(
            U.Btn("Remove now", () => _ = RunErase(), MaterialIconKind.AutoFix, accent: true),
            U.IconButton(MaterialIconKind.Undo, "Undo brush stroke", () => EraseUndo(false)),
            U.IconButton(MaterialIconKind.Redo, "Redo brush stroke", () => EraseUndo(true)),
            U.Btn("Clear strokes", () => { _eraseMask = null; Render(); }, MaterialIconKind.Broom));
        foreach (var c in row.Children) c.Margin = new Thickness(0, 0, 6, 6);
        p.Children.Add(row);
        _eraseProgress = new ProgressBar { Minimum = 0, Maximum = 100, Height = 6, IsVisible = false, Width = 280 };
        _eraseStatus = U.Caption("");
        _eraseCancel = U.Btn("Cancel", () => _eraseCts?.Cancel(), MaterialIconKind.Close);
        _eraseCancel.IsVisible = false;
        p.Children.Add(_eraseProgress);
        _eraseStatus.MaxWidth = 300;
        p.Children.Add(U.Col(6, _eraseStatus, _eraseCancel));
        p.Children.Add(U.Separator());
        p.Children.Add(Heading("Removed areas"));
        var cmp = new ToggleButton { Content = U.Row(6, U.Icon(MaterialIconKind.Compare, 16), U.Text("Compare with original", 13)) };
        Avalonia.Automation.AutomationProperties.SetName(cmp, "Compare with original");
        cmp.Click += (_, _) => { SetCompare(cmp.IsChecked == true); };
        var retry = U.BtnAsync("Retry selected", RetrySelected, MaterialIconKind.Refresh);
        var r2 = U.Wrap(cmp, retry);
        foreach (var c in r2.Children) c.Margin = new Thickness(0, 0, 6, 6);
        p.Children.Add(r2);
        p.Children.Add(U.Caption("Each removal is its own layer (Magic Eraser 1, 2, …): hide it to compare, delete it to undo just that one, or Retry for a different result."));
        return p;
    }

    public void SetCompare(bool on) { _compare = on; Render(); }

    void EraseUndo(bool redo)
    {
        var from = redo ? _eraseRedo : _eraseUndo; var to = redo ? _eraseUndo : _eraseRedo;
        if (from.Count == 0) { if (redo) DoRedo(); else DoUndo(); return; }
        to.Push((_eraseMask ?? EmptyMask()).ToPng());
        _eraseMask = SelectionMask.FromPng(from.Pop());
        if (_eraseMask.Bounds() == null) _eraseMask = null;
        Render();
    }

    /// <summary>Paints the eraser area (self-test and scripting): points are picture fractions.</summary>
    public void PaintEraseArea(IReadOnlyList<SKPoint> pts, float size)
    {
        _eraseMask ??= EmptyMask();
        _eraseMask.Brush(pts, size, 1, true);
        Render();
    }

    /// <summary>Rebuilds the brushed area at full resolution in the background and adds it as a Magic Eraser layer.</summary>
    public Task RunErase()
    {
        if (Busy) return _eraseTask ?? Task.CompletedTask;
        if (_eraseMask?.Bounds() == null) { _eraseStatus.Text = "Brush over what you want to remove first."; return Task.CompletedTask; }
        _eraseTask = DoErase(_eraseMask.Clone(), null);
        return _eraseTask;
    }

    async Task RetrySelected()
    {
        if (Selected is not { Kind: LayerKind.MagicEraser } l) { _eraseStatus.Text = "Select a Magic Eraser layer in the Layers panel to retry it."; return; }
        if (!_assets.TryGetValue(l.MaskAsset, out var png)) { _eraseStatus.Text = "That removal has no saved area to retry."; return; }
        if (Busy) return;
        _eraseTask = DoErase(SelectionMask.FromPng(png), l.Id);
        await _eraseTask;
    }

    public async Task DoErase(SelectionMask mask, string? retryId)
    {
        Commit();
        var state = _live;
        var doc = Doc.Clone();
        var existing = retryId != null ? doc.Find(retryId) : null;
        // the picture as it is below the new (or retried) layer
        var insertAt = existing != null ? doc.Layers.IndexOf(existing) : doc.Layers.FindLastIndex(x => x.Kind is LayerKind.MagicEraser or LayerKind.Background) + 1;
        var seed = existing != null ? existing.Seed + 1 : 1;
        _eraseCts = new CancellationTokenSource();
        var ct = _eraseCts.Token;
        _eraseProgress.IsVisible = true; _eraseProgress.Value = 0; _eraseCancel.IsVisible = true;
        var eraseModel = AppHost.Models.ModelFor(AiTask.ObjectRemoval);
        string? eraseDevice = null;
        _eraseStatus.Text = eraseModel != null ? $"Rebuilding the area with {eraseModel.Name}…" : "Rebuilding the area…";
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var progress = new Progress<double>(v => { _eraseProgress.Value = v * 100; _eraseStatus.Text = $"Rebuilding the area… {v:0%}"; });
            var (png, rect, maskPng, fw, fh) = await Task.Run(() =>
            {
                using var fullBase = FullBase(state);
                using var below = insertAt <= 0 ? fullBase.Copy() : LayerRenderer.Render(fullBase, doc, upTo: insertAt);
                var em = eraseModel?.Path != null ? new OnnxEngine.InpaintModel(eraseModel.Path, AppHost.Models.Config.Device) : null;
                eraseDevice = em?.Device;
                using var res = Inpaint.Fill(below, mask, seed, progress, ct, model: em) ?? throw new InvalidOperationException("Nothing to remove.");
                return (res.PatchPng(), res.Rect, mask.ToPng(), below.Width, below.Height);
            }, ct);
            if ((_live with { Layers = "" }) != (state with { Layers = "" }))
            {
                _eraseStatus.Text = "The picture changed while rebuilding; brush the area again.";
                return;
            }
            var d = EditDoc();
            var l = retryId != null ? d.Find(retryId) : null;
            if (l == null)
            {
                l = new EditLayer { Kind = LayerKind.MagicEraser, Name = d.UniqueName("Magic Eraser") };
                d.Add(l);
            }
            l.PatchAsset = d.AddAsset(png);
            l.MaskAsset = d.AddAsset(maskPng);
            l.Seed = seed;
            l.X = (rect.Left + rect.Width / 2f) / fw; l.Y = (rect.Top + rect.Height / 2f) / fh;
            l.W = rect.Width / (float)fw; l.H = rect.Height / (float)fh;
            _selId = l.Id;
            if (retryId == null) { _eraseMask = null; _eraseUndo.Clear(); _eraseRedo.Clear(); }
            PushDoc(d);
            LastEraseModel = eraseModel?.Name;
            _eraseStatus.Text = $"{(retryId == null ? "Removed" : "Rebuilt again")} in {sw.Elapsed.TotalSeconds:0.0} s ({l.Name})" +
                (eraseModel != null ? $" by {eraseModel.Name} on {eraseDevice}" : "") + ". Brush again to remove more.";
        }
        catch (OperationCanceledException) { _eraseStatus.Text = "Cancelled. Your brush strokes are still there."; }
        catch (Exception ex) { Log.Error("magic eraser", ex); _eraseStatus.Text = "Couldn't rebuild that area: " + ex.Message; }
        finally
        {
            _eraseProgress.IsVisible = false; _eraseCancel.IsVisible = false;
            Render();
        }
    }

    // ------------------------------------------------------------------ saved with the picture

    /// <summary>Layers are kept next to Ledge's data (not in the picture) so reopening the same picture brings them back.</summary>
    string ProjectDir()
    {
        var fi = new FileInfo(_path);
        var key = $"{fi.FullName.ToLowerInvariant()}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)))[..20].ToLowerInvariant();
        return System.IO.Path.Combine(AppPaths.DataDir, "edits", hash);
    }

    sealed class SavedProject
    {
        public string Source { get; set; } = "";
        public string Layers { get; set; } = "";
        public float[] Geometry { get; set; } = Array.Empty<float>();
    }

    static float[] Pack(ImageEditState s)
    {
        var c = s.Crop ?? SKRect.Empty; var q = s.Perspective ?? PerspQuad.Full;
        return new[]
        {
            s.Turns, s.FlipH ? 1 : 0, s.FlipV ? 1 : 0, s.Angle, s.SkewX, s.SkewY, s.StretchX, s.StretchY,
            s.Crop != null ? 1 : 0, c.Left, c.Top, c.Right, c.Bottom,
            s.Perspective != null ? 1 : 0, q.TL.X, q.TL.Y, q.TR.X, q.TR.Y, q.BR.X, q.BR.Y, q.BL.X, q.BL.Y,
            s.ResizeW ?? 0, s.ResizeH ?? 0, s.Brightness, s.Contrast, s.Saturation, s.Warmth, (float)s.Filter,
        };
    }

    static ImageEditState Unpack(float[] g, string layers)
    {
        if (g.Length < 29) return new ImageEditState { Layers = layers };
        return new ImageEditState
        {
            Turns = (int)g[0], FlipH = g[1] != 0, FlipV = g[2] != 0, Angle = g[3], SkewX = g[4], SkewY = g[5], StretchX = g[6], StretchY = g[7],
            Crop = g[8] != 0 ? new SKRect(g[9], g[10], g[11], g[12]) : null,
            Perspective = g[13] != 0 ? new PerspQuad(new SKPoint(g[14], g[15]), new SKPoint(g[16], g[17]), new SKPoint(g[18], g[19]), new SKPoint(g[20], g[21])) : null,
            ResizeW = g[22] > 0 ? (int)g[22] : null, ResizeH = g[23] > 0 ? (int)g[23] : null,
            Brightness = g[24], Contrast = g[25], Saturation = g[26], Warmth = g[27], Filter = (ImageFilter)(int)g[28],
            Layers = layers,
        };
    }

    public void SaveProject()
    {
        try
        {
            var dir = ProjectDir();
            var doc = Doc;
            if (doc.Layers.Count == 0)
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                return;
            }
            Directory.CreateDirectory(dir);
            var used = doc.Layers.SelectMany(l => new[] { l.MaskAsset, l.PatchAsset }).Where(a => !string.IsNullOrEmpty(a)).ToHashSet();
            foreach (var a in used)
            {
                var f = System.IO.Path.Combine(dir, a + ".png");
                if (!File.Exists(f) && _assets.TryGetValue(a, out var png)) File.WriteAllBytes(f, png);
            }
            foreach (var f in Directory.GetFiles(dir, "*.png"))
                if (!used.Contains(System.IO.Path.GetFileNameWithoutExtension(f))) File.Delete(f);
            JsonStore.Save(System.IO.Path.Combine(dir, "project.json"), new SavedProject { Source = _path, Layers = _live.Layers, Geometry = Pack(_live) });
        }
        catch (Exception ex) { Log.Error("save layers", ex); }
    }

    /// <summary>Brings back the layers saved for this picture, if any. Returns true when something was restored.</summary>
    bool RestoreProject()
    {
        try
        {
            var dir = ProjectDir();
            var file = System.IO.Path.Combine(dir, "project.json");
            if (!File.Exists(file)) return false;
            var p = JsonStore.Load<SavedProject>(file);
            if (string.IsNullOrEmpty(p.Layers)) return false;
            foreach (var f in Directory.GetFiles(dir, "*.png")) _assets[System.IO.Path.GetFileNameWithoutExtension(f)] = File.ReadAllBytes(f);
            var state = Unpack(p.Geometry, p.Layers);
            DocFor(state.Layers); // validates the JSON
            History.Push(state);
            _live = History.Current;
            return true;
        }
        catch (Exception ex) { Log.Error("restore layers", ex); return false; }
    }
}
