using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;
using SkiaSharp;

namespace Ledge.App.Ui.Images;

/// <summary>
/// The free workspace around the picture: zoom (wheel towards the cursor, pinch, buttons, Fit, 100%), pan (Hand tool,
/// middle button, Space + drag, two-finger scroll), several pictures on the canvas as their own layers (add, paste,
/// drop), selecting several layers (Shift/Ctrl+click or a selection box), moving them together, copy / cut / paste /
/// duplicate / delete, and align / distribute. Zoom and pan only change the view: the picture's size and resolution
/// and the layers are untouched.
/// </summary>
public sealed partial class ImageEditorWindow
{
    public enum FitMode { None, Picture, Content }

    // view: screen pixels per preview pixel, and where the picture's top-left corner is on the stage
    double _s = 1, _ox, _oy;
    FitMode _fit = FitMode.Picture;
    int _pw, _ph;               // preview size of the picture
    SKRect _content;            // area the preview bitmap covers, in preview pixels (the picture is 0,0 → pw,ph)
    readonly Canvas _viewCanvas = new() { ClipToBounds = true };
    bool _hand, _spaceDown, _panning;
    Point _panStart; double _panOx, _panOy;
    TextBlock _zoomText = null!;
    ToggleButton _handBtn = null!, _selectBtn = null!;
    ComboBox _exportArea = null!;

    // multi-selection: the last one is the "primary" layer the property panel edits
    readonly List<string> _sel = new();
    string? _selId
    {
        get => _sel.Count > 0 ? _sel[^1] : null;
        set { _sel.Clear(); if (value != null) _sel.Add(value); }
    }
    public IReadOnlyList<string> SelectedIds => _sel;
    Dictionary<string, EditLayer>? _dragOrigs;
    Point _marqueeStart, _marqueeEnd;
    readonly Rectangle _marquee = new() { Stroke = new SolidColorBrush(Color.FromRgb(0x1E, 0x88, 0xE5)), StrokeThickness = 1, Fill = new SolidColorBrush(Color.FromArgb(0x22, 0x1E, 0x88, 0xE5)), IsHitTestVisible = false, IsVisible = false };

    // copy / paste between editor windows
    static List<EditLayer>? s_clip;
    static Dictionary<string, byte[]> s_clipAssets = new();
    static DateTime s_clipTime;

    // ------------------------------------------------------------------ public surface

    public double ZoomPercent => _s * PreviewToFull * 100;
    public FitMode Fit => _fit;
    public bool HandTool => _hand;
    public Point ViewOrigin => new(_ox, _oy);
    public Control Stage => _stage;
    public bool ExportWholeCanvas { get => _exportArea.SelectedIndex == 1; set => _exportArea.SelectedIndex = value ? 1 : 0; }

    /// <summary>Preview pixels per full-size pixel.</summary>
    double PreviewToFull => _small.Width / (double)_fullW;

    // ------------------------------------------------------------------ layout

    void SetupCanvas()
    {
        _image.Stretch = Stretch.Fill;
        _viewCanvas.Children.Add(_image);
        _stage.Children.Add(_viewCanvas);
        _stage.Background = Brushes.Transparent;
        _layerOverlay.Children.Add(_marquee);
        _stage.AddHandler(PointerPressedEvent, StagePressed, RoutingStrategies.Tunnel);
        _stage.AddHandler(PointerMovedEvent, StageMoved, RoutingStrategies.Tunnel);
        _stage.AddHandler(PointerReleasedEvent, StageReleased, RoutingStrategies.Tunnel);
        _stage.AddHandler(PointerWheelChangedEvent, StageWheel, RoutingStrategies.Tunnel);
        _stage.GestureRecognizers.Add(new Avalonia.Input.PinchGestureRecognizer());
        _stage.AddHandler(Gestures.PinchEvent, (_, e) =>
        {
            if (e.Scale > 0) ZoomBy(e.Scale / _lastPinch, e.ScaleOrigin is { } o ? new Point(o.X * _stage.Bounds.Width, o.Y * _stage.Bounds.Height) : null);
            _lastPinch = e.Scale; e.Handled = true;
        });
        _stage.AddHandler(Gestures.PinchEndedEvent, (_, _) => _lastPinch = 1);
        DragDrop.SetAllowDrop(_stage, true);
        _stage.AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            if (e.Data.GetFiles() is { } items)
                await AddImageFiles(items.Select(i => i.TryGetLocalPath()).Where(p => p != null).Cast<string>().ToList(), e.GetPosition(_stage));
        });
        KeyUp += (_, e) => { if (e.Key == Key.Space) { _spaceDown = false; UpdateStageCursor(); } };
    }
    double _lastPinch = 1;

    /// <summary>The picture's rectangle on the stage (it may be partly off screen when zoomed in).</summary>
    Rect ImageArea() => _pw <= 0 ? default : new Rect(_ox, _oy, _pw * _s, _ph * _s);

    void LayoutImage()
    {
        Canvas.SetLeft(_image, _ox + _content.Left * _s);
        Canvas.SetTop(_image, _oy + _content.Top * _s);
        _image.Width = Math.Max(1, _content.Width * _s);
        _image.Height = Math.Max(1, _content.Height * _s);
        if (_zoomText != null) _zoomText.Text = $"{ZoomPercent:0}%";
    }

    /// <summary>Called after each render with the picture's preview size and the area the bitmap covers.</summary>
    void ViewAfterRender(int pw, int ph, SKRect content)
    {
        var changed = pw != _pw || ph != _ph;
        if (changed && _pw > 0 && _fit == FitMode.None)
        {
            // keep the picture's centre where it was
            var cx = _ox + _pw * _s / 2; var cy = _oy + _ph * _s / 2;
            _ox = cx - pw * _s / 2; _oy = cy - ph * _s / 2;
        }
        _pw = pw; _ph = ph; _content = content;
        if (_fit != FitMode.None) ApplyFit(_fit); else LayoutImage();
    }

    void ApplyFit(FitMode mode)
    {
        var sw = _stage.Bounds.Width; var sh = _stage.Bounds.Height;
        if (sw <= 1 || sh <= 1 || _pw <= 0) { _fit = mode; return; }
        var r = mode == FitMode.Content ? _content : new SKRect(0, 0, _pw, _ph);
        var s = Math.Min((sw - 40) / r.Width, (sh - 40) / r.Height);
        _s = Math.Clamp(s, 0.01 / PreviewToFull, 32 / PreviewToFull);
        _ox = (sw - r.Width * _s) / 2 - r.Left * _s;
        _oy = (sh - r.Height * _s) / 2 - r.Top * _s;
        _fit = mode;
        LayoutImage();
        DrawCrop(); DrawLayerOverlay();
    }

    public void FitToScreen() => ApplyFit(FitMode.Content);
    public void ResetView() => ApplyFit(FitMode.Picture);
    public void ZoomTo100() => SetZoom(100);

    /// <summary>Sets the zoom (percent of the full-size picture's pixels), keeping <paramref name="anchor"/> still.</summary>
    public void SetZoom(double percent, Point? anchor = null)
    {
        var ns = Math.Clamp(percent, 1, 3200) / 100 / PreviewToFull;
        var a = anchor ?? new Point(_stage.Bounds.Width / 2, _stage.Bounds.Height / 2);
        _ox = a.X - (a.X - _ox) * ns / _s;
        _oy = a.Y - (a.Y - _oy) * ns / _s;
        _s = ns;
        _fit = FitMode.None;
        LayoutImage();
        DrawCrop(); DrawLayerOverlay(); UpdateCursor();
    }

    public void ZoomBy(double factor, Point? anchor = null) => SetZoom(ZoomPercent * factor, anchor);

    public void PanBy(double dx, double dy)
    {
        _ox += dx; _oy += dy;
        _fit = FitMode.None;
        LayoutImage();
        DrawCrop(); DrawLayerOverlay();
    }

    static readonly double[] ZoomSteps = { 1, 2, 3, 5, 8, 10, 12.5, 16.7, 25, 33, 50, 67, 100, 150, 200, 300, 400, 600, 800, 1200, 1600, 2400, 3200 };

    public void ZoomStep(int dir, Point? anchor = null)
    {
        var z = ZoomPercent;
        var next = dir > 0 ? ZoomSteps.FirstOrDefault(s => s > z * 1.01, 3200) : ZoomSteps.LastOrDefault(s => s < z * 0.99, 1);
        SetZoom(next, anchor);
    }

    // ------------------------------------------------------------------ pan and zoom input

    void StagePressed(object? sender, PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(_stage).Properties;
        if (props.IsMiddleButtonPressed || props.IsLeftButtonPressed && (_hand || _spaceDown))
        {
            _panning = true;
            _panStart = e.GetPosition(_stage); _panOx = _ox; _panOy = _oy;
            e.Pointer.Capture(_stage);
            UpdateStageCursor();
            e.Handled = true;
        }
    }

    void StageMoved(object? sender, PointerEventArgs e)
    {
        if (!_panning) return;
        var p = e.GetPosition(_stage);
        _ox = _panOx + p.X - _panStart.X; _oy = _panOy + p.Y - _panStart.Y;
        _fit = FitMode.None;
        LayoutImage(); DrawCrop(); DrawLayerOverlay();
        e.Handled = true;
    }

    void StageReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_panning) return;
        _panning = false;
        e.Pointer.Capture(null);
        UpdateStageCursor();
        e.Handled = true;
    }

    void StageWheel(object? sender, PointerWheelEventArgs e)
    {
        var p = e.GetPosition(_stage);
        if (e.Delta.X != 0 || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            // two-finger scroll on a touchpad (or Shift + wheel) pans
            var dx = e.Delta.X != 0 ? e.Delta.X : e.Delta.Y;
            var dy = e.Delta.X != 0 ? e.Delta.Y : 0;
            PanBy(dx * 40, dy * 40);
        }
        else ZoomBy(Math.Pow(1.0015, e.Delta.Y * 120), p); // one notch ≈ 20%, towards the cursor
        e.Handled = true;
    }

    void UpdateStageCursor()
    {
        _stage.Cursor = _panning ? new Cursor(StandardCursorType.SizeAll) : _hand || _spaceDown ? new Cursor(StandardCursorType.Hand) : null;
        _layerOverlay.IsHitTestVisible = !(_hand || _spaceDown);
        _overlay.IsHitTestVisible = !(_hand || _spaceDown);
    }

    public void SetHandTool(bool on)
    {
        _hand = on;
        _handBtn.IsChecked = on; _selectBtn.IsChecked = !on;
        if (!on && _tab == TabDraw) SetTool(DrawTool.Select);
        UpdateStageCursor();
    }

    /// <summary>Space held down = temporary Hand tool (not while typing).</summary>
    bool OnSpace(KeyEventArgs e)
    {
        if (e.Key != Key.Space || e.Source is TextBox) return false;
        if (!_spaceDown) { _spaceDown = true; UpdateStageCursor(); }
        return true;
    }

    // ------------------------------------------------------------------ toolbar

    Control CanvasToolbar()
    {
        _selectBtn = new ToggleButton { Content = U.Icon(MaterialIconKind.CursorDefaultOutline, 16), Padding = new Thickness(6, 4), IsChecked = true };
        ToolTip.SetTip(_selectBtn, "Selection tool (V)"); Avalonia.Automation.AutomationProperties.SetName(_selectBtn, "Selection tool");
        _selectBtn.Click += (_, _) => SetHandTool(false);
        _handBtn = new ToggleButton { Content = U.Icon(MaterialIconKind.HandBackRightOutline, 16), Padding = new Thickness(6, 4) };
        ToolTip.SetTip(_handBtn, "Hand tool: drag to move around (H, or hold Space)"); Avalonia.Automation.AutomationProperties.SetName(_handBtn, "Hand tool");
        _handBtn.Click += (_, _) => SetHandTool(_handBtn.IsChecked == true);
        _zoomText = new TextBlock { Width = 48, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
        Avalonia.Automation.AutomationProperties.SetName(_zoomText, "Zoom");
        var zoomMenu = new Button { Content = _zoomText, Padding = new Thickness(2, 4), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        ToolTip.SetTip(zoomMenu, "Zoom level");
        var zm = new MenuFlyout();
        foreach (var z in new[] { 25, 50, 100, 200, 400 }) zm.Items.Add(new MenuItem { Header = z + "%", Command = new Cmd(() => SetZoom(z)) });
        zoomMenu.Flyout = zm;
        var align = new Button { Content = U.Icon(MaterialIconKind.AlignHorizontalLeft, 16), Padding = new Thickness(6, 4), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        ToolTip.SetTip(align, "Align and distribute the selected layers"); Avalonia.Automation.AutomationProperties.SetName(align, "Align");
        var am = new MenuFlyout();
        foreach (var (h, label) in new[] { ("left", "Align left"), ("hcenter", "Align centres horizontally"), ("right", "Align right"), ("top", "Align top"), ("vcenter", "Align middles vertically"), ("bottom", "Align bottom") })
            am.Items.Add(new MenuItem { Header = label, Command = new Cmd(() => AlignSelected(h)) });
        am.Items.Add(new Separator());
        am.Items.Add(new MenuItem { Header = "Distribute horizontally", Command = new Cmd(() => Distribute(true)) });
        am.Items.Add(new MenuItem { Header = "Distribute vertically", Command = new Cmd(() => Distribute(false)) });
        align.Flyout = am;
        Button Tb(MaterialIconKind k, string tip, Action a)
        {
            var b = U.IconButton(k, tip, a, 16);
            b.Padding = new Thickness(6, 4);
            return b;
        }
        var bar = U.Row(2,
            _selectBtn, _handBtn, Sep(),
            Tb(MaterialIconKind.MagnifyMinusOutline, "Zoom out (Ctrl+-)", () => ZoomStep(-1)),
            zoomMenu,
            Tb(MaterialIconKind.MagnifyPlusOutline, "Zoom in (Ctrl++)", () => ZoomStep(1)), Sep(),
            Tb(MaterialIconKind.FitToScreenOutline, "Fit to screen: everything on the canvas (Shift+1)", FitToScreen),
            Tb(MaterialIconKind.Numeric1BoxOutline, "100% zoom: actual pixels (Ctrl+1)", ZoomTo100),
            Tb(MaterialIconKind.Restore, "Reset view: the picture, fitted (Ctrl+0)", ResetView), Sep(),
            Tb(MaterialIconKind.ImagePlusOutline, "Add pictures to the canvas", () => _ = AddImagesPicker()),
            align);
        return new Border
        {
            Child = bar, Padding = new Thickness(4, 2), CornerRadius = new CornerRadius(8), Margin = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0xFA, 0xFA, 0xFA)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)), BorderThickness = new Thickness(1),
            BoxShadow = BoxShadows.Parse("0 2 8 0 #30000000"),
        }.Also(b => b.Classes.Add("canvasbar"));
        static Control Sep() => new Border { Width = 1, Height = 18, Margin = new Thickness(3, 0), Background = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)) };
    }

    sealed class Cmd(Action a) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? p) => true;
        public void Execute(object? p) => U.Safe(a);
    }

    Control ExportAreaBox()
    {
        _exportArea = U.Combo(new[] { "Picture area", "Whole canvas" }, "Picture area");
        Avalonia.Automation.AutomationProperties.SetName(_exportArea, "Save area");
        ToolTip.SetTip(_exportArea, "Save and copy just the picture, or everything on the canvas (pictures placed outside it too)");
        _exportArea.SelectionChanged += (_, _) => { if (_baseCache != null) Render(); };
        return _exportArea;
    }

    // ------------------------------------------------------------------ keyboard

    bool CanvasKey(KeyEventArgs e)
    {
        if (e.Source is TextBox) return false;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (OnSpace(e)) return true;
        if (ctrl && e.Key is Key.OemPlus or Key.Add) { ZoomStep(1); return true; }
        if (ctrl && e.Key is Key.OemMinus or Key.Subtract) { ZoomStep(-1); return true; }
        if (ctrl && e.Key is Key.D0 or Key.NumPad0) { ResetView(); return true; }
        if (ctrl && e.Key is Key.D1 or Key.NumPad1) { ZoomTo100(); return true; }
        if (shift && e.Key == Key.D1) { FitToScreen(); return true; }
        if (!ctrl && e.Key == Key.H) { SetHandTool(true); return true; }
        if (!ctrl && e.Key == Key.V) { SetHandTool(false); return true; }
        if (_tab < TabDraw || _cropMode || _perspMode) return false;
        if (ctrl && e.Key == Key.A) { SelectAll(); return true; }
        if (ctrl && e.Key == Key.C) { CopySelection(); return true; }
        if (ctrl && e.Key == Key.X) { CopySelection(); DeleteSelected(); return true; }
        if (ctrl && e.Key == Key.V) { _ = Paste(); return true; }
        if (ctrl && e.Key == Key.D) { DuplicateSelected(); return true; }
        if (_sel.Count > 0 && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var step = (shift ? 10 : 1) / (float)Math.Max(1, _pw);
            float dx = e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0;
            float dy = e.Key == Key.Up ? -step * _pw / _ph : e.Key == Key.Down ? step * _pw / _ph : 0;
            NudgeSelected(dx, dy);
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ several pictures

    async Task AddImagesPicker()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add pictures to the canvas", AllowMultiple = true,
            FileTypeFilter = new[] { new FilePickerFileType("Pictures") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif" } } },
        });
        await AddImageFiles(files.Select(f => f.TryGetLocalPath()).Where(p => p != null).Cast<string>().ToList());
    }

    public async Task AddImageFiles(IReadOnlyList<string> paths, Point? at = null)
    {
        var pngs = await Task.Run(() => paths.Where(ImageTools.IsImage).Select(p =>
        {
            try
            {
                using var b = ImageTools.Load(p);
                // keep the picture's own resolution (very large ones are capped at 6000 px)
                var k = Math.Min(1.0, 6000.0 / Math.Max(b.Width, b.Height));
                using var s = k < 1 ? ImageJobs.ResizeBitmap(b, (int)(b.Width * k), (int)(b.Height * k)) : b.Copy();
                return (Path: p, Png: ImageTools.Encode(s, ImageFormat.Png, 100));
            }
            catch (Exception ex) { Log.Error("add image " + p, ex); return (Path: p, Png: (byte[]?)null); }
        }).ToList());
        var added = new List<string>();
        var d = EditDoc();
        foreach (var (p, png) in pngs)
            if (png != null) added.Add(AddImageLayer(d, png, System.IO.Path.GetFileNameWithoutExtension(p), at, added.Count).Id);
        if (added.Count == 0) { Toast.Show("Those files aren't pictures Ledge can open."); return; }
        Commit();
        PushDoc(d);
        if (_tab != TabDraw) SelectTab(TabDraw);
        SetTool(DrawTool.Select);
        SelectMany(added);
    }

    public void AddImage(byte[] png, string name, Point? at = null)
    {
        Commit();
        var d = EditDoc();
        var l = AddImageLayer(d, png, name, at, 0);
        PushDoc(d);
        if (_tab != TabDraw) SelectTab(TabDraw);
        SetTool(DrawTool.Select);
        Select(l.Id);
    }

    /// <summary>A picture layer at its own size (fractions of the picture), centred in view or at a stage point.</summary>
    EditLayer AddImageLayer(LayerDoc d, byte[] png, string name, Point? at, int index)
    {
        using var bmp = SKBitmap.Decode(png) ?? throw new InvalidDataException("not a picture");
        var outSize = ImageEdit.OutputSize(_live with { ResizeW = null, ResizeH = null }, _fullW, _fullH);
        float fw = Math.Max(1, outSize.Width), fh = Math.Max(1, outSize.Height);
        // its own pixel size, made smaller only when it would be bigger than the picture
        var k = Math.Min(1f, Math.Min(fw * 0.8f / bmp.Width, fh * 0.8f / bmp.Height));
        var w = bmp.Width * k / fw; var h = bmp.Height * k / fh;
        var centre = at is { } p ? ToPx(p) : ToPx(new Point(_stage.Bounds.Width / 2, _stage.Bounds.Height / 2));
        var l = new EditLayer
        {
            Kind = LayerKind.Image, Name = string.IsNullOrWhiteSpace(name) ? d.UniqueName("Picture") : name,
            PatchAsset = d.AddAsset(png),
            X = centre.X / Math.Max(1, _pw) + index * 0.03f, Y = centre.Y / Math.Max(1, _ph) + index * 0.03f, W = w, H = h,
        };
        d.Add(l);
        return l;
    }

    // ------------------------------------------------------------------ selection

    public void SelectMany(IEnumerable<string> ids)
    {
        _sel.Clear();
        foreach (var id in ids) if (!_sel.Contains(id)) _sel.Add(id);
        RebuildProps(); RefreshLayers(force: true); DrawLayerOverlay();
    }

    public void ToggleSelect(string id)
    {
        if (!_sel.Remove(id)) _sel.Add(id);
        RebuildProps(); RefreshLayers(force: true); DrawLayerOverlay();
    }

    public void SelectAll() => SelectMany(Doc.Layers.Where(l => l.IsElement && l.Visible && !l.Locked).Select(l => l.Id));

    /// <summary>A layer's rotated bounding box, in preview pixels.</summary>
    SKRect? Box(EditLayer l)
    {
        if (LayerGeometry.Bounds(l, _pw, _ph) is not { } r) return null;
        if (l.Rotation == 0 || !l.CanRotate) return r;
        var m = SKMatrix.CreateRotationDegrees(l.Rotation, r.MidX, r.MidY);
        var pts = new[] { m.MapPoint(r.Left, r.Top), m.MapPoint(r.Right, r.Top), m.MapPoint(r.Right, r.Bottom), m.MapPoint(r.Left, r.Bottom) };
        return new SKRect(pts.Min(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.X), pts.Max(p => p.Y));
    }

    IEnumerable<EditLayer> SelectedLayers(LayerDoc d) => d.Layers.Where(l => _sel.Contains(l.Id));

    void NudgeSelected(float dx, float dy)
    {
        var d = EditDoc();
        var any = false;
        foreach (var l in SelectedLayers(d).Where(l => !l.Locked && l.IsElement)) { LayerGeometry.Translate(l, dx, dy); any = true; }
        if (any) LiveDoc(d);
    }

    // ------------------------------------------------------------------ align and distribute

    /// <summary>Aligns the selected layers: to each other when several are selected, to the picture when one is.</summary>
    public void AlignSelected(string how)
    {
        var d = EditDoc();
        var items = SelectedLayers(d).Where(l => l.IsElement && !l.Locked).Select(l => (L: l, B: Box(l))).Where(x => x.B != null).Select(x => (x.L, B: x.B!.Value)).ToList();
        if (items.Count == 0) { Toast.Show("Select one or more layers first."); return; }
        var target = items.Count == 1 ? new SKRect(0, 0, _pw, _ph) : new SKRect(items.Min(i => i.B.Left), items.Min(i => i.B.Top), items.Max(i => i.B.Right), items.Max(i => i.B.Bottom));
        foreach (var (l, b) in items)
        {
            float dx = how switch { "left" => target.Left - b.Left, "right" => target.Right - b.Right, "hcenter" => target.MidX - b.MidX, _ => 0 };
            float dy = how switch { "top" => target.Top - b.Top, "bottom" => target.Bottom - b.Bottom, "vcenter" => target.MidY - b.MidY, _ => 0 };
            LayerGeometry.Translate(l, dx / _pw, dy / _ph);
        }
        PushDoc(d);
    }

    /// <summary>Spreads 3 or more selected layers so the gaps between them are equal.</summary>
    public void Distribute(bool horizontal)
    {
        var d = EditDoc();
        var items = SelectedLayers(d).Where(l => l.IsElement && !l.Locked).Select(l => (L: l, B: Box(l))).Where(x => x.B != null).Select(x => (x.L, B: x.B!.Value)).ToList();
        if (items.Count < 3) { Toast.Show("Select at least 3 layers to distribute."); return; }
        items = horizontal ? items.OrderBy(i => i.B.Left).ToList() : items.OrderBy(i => i.B.Top).ToList();
        float start = horizontal ? items[0].B.Left : items[0].B.Top;
        float end = horizontal ? items[^1].B.Right : items[^1].B.Bottom;
        float total = items.Sum(i => horizontal ? i.B.Width : i.B.Height);
        var gap = (end - start - total) / (items.Count - 1);
        var pos = start;
        foreach (var (l, b) in items)
        {
            if (horizontal) LayerGeometry.Translate(l, (pos - b.Left) / _pw, 0);
            else LayerGeometry.Translate(l, 0, (pos - b.Top) / _ph);
            pos += (horizontal ? b.Width : b.Height) + gap;
        }
        PushDoc(d);
    }

    // ------------------------------------------------------------------ copy and paste

    public int CopySelection()
    {
        var d = Doc;
        var layers = SelectedLayers(d).Where(l => l.IsElement).Select(l => l.Clone()).ToList();
        if (layers.Count == 0) return 0;
        s_clip = layers;
        s_clipAssets = layers.SelectMany(l => new[] { l.PatchAsset, l.MaskAsset }).Where(a => !string.IsNullOrEmpty(a) && _assets.ContainsKey(a)).Distinct().ToDictionary(a => a, a => _assets[a]);
        s_clipTime = DateTime.Now;
        Toast.Show(layers.Count == 1 ? $"Copied {layers[0].Name}." : $"Copied {layers.Count} layers.");
        return layers.Count;
    }

    /// <summary>Pastes copied layers, or a picture from the clipboard (whichever was copied last).</summary>
    public async Task Paste()
    {
        var newestSystem = AppHost.Clipboard?.Items.Where(i => !i.Pinned).Select(i => i.Copied).DefaultIfEmpty(DateTime.MinValue).Max() ?? DateTime.MinValue;
        if (s_clip != null && (newestSystem == DateTime.MinValue || s_clipTime >= newestSystem.AddSeconds(-1))) { PasteLayers(); return; }
        var png = await AppHost.Platform.GetClipboardImageAsync();
        if (png != null) { AddImage(png, "Pasted picture"); return; }
        var files = await AppHost.Platform.GetClipboardFilesAsync();
        if (files.Any(ImageTools.IsImage)) { await AddImageFiles(files); return; }
        if (s_clip != null) { PasteLayers(); return; }
        Toast.Show("Nothing to paste: copy a picture or a layer first.");
    }

    void PasteLayers()
    {
        if (s_clip == null) return;
        Commit();
        var d = EditDoc();
        foreach (var (k, v) in s_clipAssets) _assets.TryAdd(k, v);
        var ids = new List<string>();
        foreach (var src in s_clip)
        {
            var l = src.Clone();
            l.Id = Guid.NewGuid().ToString("N")[..10];
            l.Name = d.Layers.Any(x => x.Name == l.Name) ? l.Name + " copy" : l.Name;
            l.Locked = false; l.Visible = true;
            LayerGeometry.Translate(l, 0.02f, 0.02f);
            d.Layers.Add(l);
            ids.Add(l.Id);
        }
        PushDoc(d);
        SelectMany(ids);
    }
}
