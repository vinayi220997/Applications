using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;
using SkiaSharp;

namespace Ledge.App.Ui.Images;

/// <summary>
/// Editing canvas: crop (drag the box, its 4 corners or 4 edges; ratio presets or a custom ratio; Shift keeps the ratio,
/// Alt resizes from the centre), perspective crop (4 free corners straightened into a rectangle), rotate and flip, straighten, free transform
/// (skew and stretch), resize, brightness / contrast / saturation / warmth, and a few one-click looks; plus layers
/// (text, brush, lines, shapes, background changes and Magic Eraser removals, see ImageEditorWindow.Layers.cs). Undo and redo.
/// The preview works on a smaller copy; Save applies the same edits to the full-size picture.
/// </summary>
public sealed partial class ImageEditorWindow : Window
{
    public static ImageEditorWindow? Last { get; private set; }
    public static void Open(string path)
    {
        App.Bar?.OpenFlyout?.Hide();
        try
        {
            var w = new ImageEditorWindow(path);
            Last = w;
            w.Closed += (_, _) => { if (Last == w) Last = null; };
            w.Show();
            w.Activate();
        }
        catch (Exception ex) { Toast.Show("Can't open that picture: " + ex.Message, error: true); }
    }

    readonly string _path;
    readonly SKBitmap _small;   // preview copy (longest side ≤ 1400)
    readonly int _fullW, _fullH;
    public EditHistory History { get; } = new();
    ImageEditState _live = new();
    bool _cropMode;
    SKRect _crop = SKRect.Create(0, 0, 1, 1);
    double? _cropAspect; // width / height in output pixels, null = free
    bool _perspMode;
    PerspQuad _quad = PerspQuad.Full;
    Button _perspBtn = null!;
    StackPanel _customRatio = null!;
    NumericUpDown _ratioW = null!, _ratioH = null!;
    ComboBox _aspectBox = null!;
    bool _syncing;

    readonly Image _image = new() { Stretch = Stretch.Uniform };
    readonly Canvas _overlay = new() { Background = Brushes.Transparent, IsVisible = false };
    readonly Grid _stage = new();
    readonly TextBlock _status = new() { FontSize = 12, Opacity = 0.8, VerticalAlignment = VerticalAlignment.Center };
    readonly DispatcherTimer _renderTimer, _commitTimer;
    readonly List<(Slider Slider, Func<ImageEditState, double> Get)> _sliders = new();
    Button _undo = null!, _redo = null!, _cropBtn = null!;
    NumericUpDown _rw = null!, _rh = null!;
    CheckBox _rKeep = null!;

    public ImageEditState State => _live;
    public bool CropMode => _cropMode;
    public bool PerspectiveMode => _perspMode;
    public PerspQuad Quad => _quad;
    public SKRect CropBox => _crop;
    public string Status => _status.Text ?? "";
    public Bitmap? PreviewBitmap => _image.Source as Bitmap;

    ImageEditorWindow(string path)
    {
        _path = path;
        using (var full = ImageTools.Load(path))
        {
            _fullW = full.Width; _fullH = full.Height;
            var k = Math.Min(1.0, 1400.0 / Math.Max(full.Width, full.Height));
            _small = ImageJobs.ResizeBitmap(full, Math.Max(1, (int)(full.Width * k)), Math.Max(1, (int)(full.Height * k)));
        }
        Title = "Editing canvas - " + System.IO.Path.GetFileName(path) + " - Ledge";
        Width = 1380; Height = 820; MinWidth = 960; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = App.Bar?.Icon;

        _renderTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Background, (_, _) => { _renderTimer!.Stop(); Render(); });
        _commitTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Background, (_, _) => { _commitTimer!.Stop(); Commit(); });

        SetupCanvas();
        _stage.Children.Add(_layerOverlay);
        _stage.Children.Add(_overlay);
        _stage.SizeChanged += (_, _) => { if (_fit != FitMode.None) ApplyFit(_fit); else LayoutImage(); DrawCrop(); DrawLayerOverlay(); UpdateCursor(); };
        WireCrop();
        WirePerspective();
        WireLayerCanvas();
        var restored = RestoreProject();

        var stageGrid = new Grid();
        stageGrid.Children.Add(_stage);
        stageGrid.Children.Add(CanvasToolbar());
        var stageHost = new Border { Background = new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)), CornerRadius = new CornerRadius(8), Padding = new Thickness(0), Child = stageGrid, ClipToBounds = true };
        var tools = new TabControl { TabStripPlacement = Avalonia.Controls.Dock.Top, Width = 330 };
        _tabs = tools;
        tools.ItemsSource = new[]
        {
            new TabItem { Header = "Crop", FontSize = 13, Content = new ScrollViewer { Content = CropTab() } },
            new TabItem { Header = "Transform", FontSize = 13, Content = new ScrollViewer { Content = TransformTab() } },
            new TabItem { Header = "Adjust", FontSize = 13, Content = new ScrollViewer { Content = AdjustTab() } },
            new TabItem { Header = "Drawing & Elements", FontSize = 13, Content = new ScrollViewer { Content = DrawTab() } },
            new TabItem { Header = "Background", FontSize = 13, Content = new ScrollViewer { Content = BackgroundTab() } },
            new TabItem { Header = "Magic Eraser", FontSize = 13, Content = new ScrollViewer { Content = EraserTab() } },
        };
        tools.SelectionChanged += (_, e) => { if (e.Source == tools) OnTabChanged(tools.SelectedIndex); };
        var layersPanel = LayersPanel();

        _undo = U.IconButton(MaterialIconKind.Undo, "Undo (Ctrl+Z)", () => DoUndo());
        _redo = U.IconButton(MaterialIconKind.Redo, "Redo (Ctrl+Y)", () => DoRedo());
        var top = U.Row(6, _undo, _redo, U.Btn("Reset all", () => { Push(new ImageEditState()); }, MaterialIconKind.Restore),
            new Border { Width = 16 },
            U.BtnAsync("Save copy", () => SaveCopy(null), MaterialIconKind.ContentSaveOutline, accent: true),
            U.BtnAsync("Save as…", SaveAsPicker, MaterialIconKind.ContentSaveEditOutline),
            U.BtnAsync("Copy", CopyResult, MaterialIconKind.ContentCopy),
            ExportAreaBox());
        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        bottom.Children.Add(_status);

        var center = new DockPanel();
        DockPanel.SetDock(top, Avalonia.Controls.Dock.Top); top.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(bottom, Avalonia.Controls.Dock.Bottom);
        center.Children.Add(top); center.Children.Add(bottom); center.Children.Add(stageHost);
        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(tools, Avalonia.Controls.Dock.Left);
        tools.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(layersPanel, Avalonia.Controls.Dock.Right);
        root.Children.Add(tools); root.Children.Add(layersPanel); root.Children.Add(center);
        Content = root;

        KeyDown += (_, e) =>
        {
            var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (ctrl && e.Key == Key.Z && e.Source is not TextBox) { DoUndo(); e.Handled = true; }
            else if (CanvasKey(e)) e.Handled = true;
            else if (ctrl && e.Key == Key.Y) { DoRedo(); e.Handled = true; }
            else if (e.Key == Key.Enter && _cropMode) { ApplyCrop(); e.Handled = true; }
            else if (e.Key == Key.Escape && _cropMode) { CancelCrop(); e.Handled = true; }
            else if (e.Key == Key.Enter && _perspMode) { ApplyPerspective(); e.Handled = true; }
            else if (e.Key == Key.Escape && _perspMode) { CancelPerspective(); e.Handled = true; }
            else if (e.Key is Key.Delete or Key.Back && _selId != null && e.Source is not TextBox && _tab >= TabDraw) { DeleteSelected(); e.Handled = true; }
            else if (e.Key == Key.Escape && _selId != null && e.Source is not TextBox) { Select(null); e.Handled = true; }
        };
        Closed += (_, _) => { Commit(); SaveProject(); DisposeLayerCaches(); _small.Dispose(); };
        Render();
        if (restored) _status.Text += "  ·  layers from last time restored";
    }

    // ------------------------------------------------------------------ state

    void Push(ImageEditState s) { _commitTimer.Stop(); History.Push(s); _live = History.Current; SyncControls(); Render(); }
    void Live(ImageEditState s) { _live = s; _renderTimer.Stop(); _renderTimer.Start(); _commitTimer.Stop(); _commitTimer.Start(); }
    void Commit() { if (_live != History.Current) History.Push(_live); UpdateButtons(); RefreshLayers(); }
    public void DoUndo() { Commit(); if (History.Undo()) { _live = History.Current; SyncControls(); Render(); AfterHistoryJump(); } }
    public void DoRedo() { if (History.Redo()) { _live = History.Current; SyncControls(); Render(); AfterHistoryJump(); } }
    void AfterHistoryJump() { RefreshLayers(force: true); RebuildProps(); SyncBackgroundControls(); }
    /// <summary>For the self-test: apply a change as if made with the controls.</summary>
    public void Apply(Func<ImageEditState, ImageEditState> change) => Push(change(_live));

    void UpdateButtons()
    {
        _undo.IsEnabled = History.CanUndo || _live != History.Current;
        _redo.IsEnabled = History.CanRedo;
    }

    void SyncControls()
    {
        _syncing = true;
        foreach (var (slider, get) in _sliders) slider.Value = get(_live);
        _rw.Value = _live.ResizeW ?? 0; _rh.Value = _live.ResizeH ?? 0;
        _syncing = false;
        UpdateButtons();
    }

    // ------------------------------------------------------------------ rendering

    void Render()
    {
        var shown = _perspMode ? _live with { Crop = null, Perspective = null } : _cropMode ? _live with { Crop = null } : _live;
        using var bmp = RenderPreview(shown, out var content);
        _image.Source = ToAvalonia(bmp);
        ViewAfterRender(_baseCache!.Width, _baseCache.Height, content);
        var outSize = ImageEdit.OutputSize(_live, _fullW, _fullH);
        if (_exportArea != null && ExportWholeCanvas && DocFor(_live.Layers) is { Layers.Count: > 0 } wd)
        {
            var r = ContentBounds(wd, outSize.Width, outSize.Height);
            outSize = new((int)r.Width, (int)r.Height);
        }
        _status.Text = $"Original {_fullW} × {_fullH} px  ·  Output {outSize.Width} × {outSize.Height} px" + (_live.IsIdentity ? "  ·  no changes" : Describe(_live) is { Length: > 0 } dsc ? "  ·  " + dsc : "");
        var layers = DocFor(_live.Layers).Layers.Count;
        if (layers > 0) _status.Text += $"  ·  {layers} layer{(layers == 1 ? "" : "s")}";
        UpdateButtons();
        DrawCrop();
        RefreshLayers();
        DrawLayerOverlay();
    }

    static string Describe(ImageEditState s)
    {
        var parts = new List<string>();
        if (s.Perspective is { IsFull: false }) parts.Add("perspective");
        if (s.Crop != null) parts.Add("cropped");
        if (s.Turns % 4 != 0) parts.Add($"turned {s.Turns % 4 * 90}°");
        if (s.FlipH) parts.Add("flipped ↔"); if (s.FlipV) parts.Add("flipped ↕");
        if (s.Angle != 0) parts.Add($"straightened {s.Angle:0.#}°");
        if (s.SkewX != 0 || s.SkewY != 0 || s.StretchX != 1 || s.StretchY != 1) parts.Add("transformed");
        if (s.ResizeW is > 0 || s.ResizeH is > 0) parts.Add("resized");
        if (s.Brightness != 0 || s.Contrast != 0 || s.Saturation != 0 || s.Warmth != 0) parts.Add("adjusted");
        if (s.Filter != ImageFilter.None) parts.Add(s.Filter.ToString().ToLowerInvariant());
        return string.Join(", ", parts);
    }

    static WriteableBitmap ToAvalonia(SKBitmap src)
    {
        using var rgba = src.ColorType == SKColorType.Rgba8888 ? null : src.Copy(SKColorType.Rgba8888);
        var b = rgba ?? src;
        var wb = new WriteableBitmap(new PixelSize(b.Width, b.Height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Premul);
        using var fb = wb.Lock();
        var rowBytes = Math.Min(fb.RowBytes, b.RowBytes);
        unsafe
        {
            var srcPtr = (byte*)b.GetPixels();
            var dst = (byte*)fb.Address;
            for (var y = 0; y < b.Height; y++)
                Buffer.MemoryCopy(srcPtr + y * b.RowBytes, dst + y * fb.RowBytes, fb.RowBytes, rowBytes);
        }
        return wb;
    }

    // ------------------------------------------------------------------ tabs

    Slider Slide(string label, double min, double max, Func<ImageEditState, double> get, Func<ImageEditState, double, ImageEditState> set, StackPanel into, string unit = "")
    {
        var value = new TextBlock { FontSize = 12, Opacity = 0.7, Width = 46, TextAlignment = TextAlignment.Right };
        var s = new Slider { Minimum = min, Maximum = max, Value = get(_live), Width = 200 };
        void Show() => value.Text = (max - min) <= 3 ? s.Value.ToString("0.00") : s.Value.ToString("0") + unit;
        s.ValueChanged += (_, _) => { Show(); if (!_syncing) Live(set(_live, s.Value)); };
        Show();
        var reset = U.IconButton(MaterialIconKind.Restore, "Reset " + label.ToLowerInvariant(), () => Push(set(_live, get(new ImageEditState()))), 14);
        into.Children.Add(U.Col(0, U.Text(label, 13), U.Row(4, s, value, reset)));
        _sliders.Add((s, get));
        return s;
    }

    Control CropTab()
    {
        var p = U.Col(10);
        _cropBtn = U.Btn("Crop…", () => { if (_cropMode) ApplyCrop(); else StartCrop(); }, MaterialIconKind.Crop, accent: true);
        _aspectBox = new ComboBox { MinWidth = 160 };
        Avalonia.Automation.AutomationProperties.SetName(_aspectBox, "Ratio");
        _ratioW = U.Number(16, 1, CropMath.MaxRatioSide); _ratioH = U.Number(9, 1, CropMath.MaxRatioSide);
        _ratioW.Width = 100; _ratioH.Width = 100;
        Avalonia.Automation.AutomationProperties.SetName(_ratioW, "Ratio width");
        Avalonia.Automation.AutomationProperties.SetName(_ratioH, "Ratio height");
        _saveRatio = U.Btn("Save ratio", () => SaveCustomRatio(), MaterialIconKind.ContentSaveOutline);
        _ratioNote = U.Caption("");
        _customRatio = U.Col(6, U.Row(6, U.Text("Width"), _ratioW, U.Text("Height"), _ratioH), U.Row(8, _saveRatio, _ratioNote));
        _customRatio.IsVisible = false;
        _savedRatios = U.Wrap();
        FillRatios("Free");
        _aspectBox.SelectionChanged += (_, _) => { if (!_fillingRatios) RatioChanged(); };
        _ratioW.ValueChanged += (_, _) => RatioChanged();
        _ratioH.ValueChanged += (_, _) => RatioChanged();
        p.Children.Add(U.Text("Crop", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
        p.Children.Add(U.Caption("Press Crop, then drag the box, its corners or its edges. Shift keeps the shape, Alt resizes from the centre. Apply with the button, Enter or a double-click; Esc cancels."));
        p.Children.Add(U.Row(6, U.Text("Ratio"), _aspectBox));
        p.Children.Add(_customRatio);
        p.Children.Add(_savedRatios);
        p.Children.Add(U.Wrap(_cropBtn, U.Btn("Cancel", CancelCrop), U.Btn("Remove crop", () => Push(_live with { Crop = null }))).Also(w => { foreach (var c in w.Children) c.Margin = new Thickness(0, 0, 6, 6); }));
        p.Children.Add(U.Separator());
        p.Children.Add(U.Text("Perspective crop", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
        p.Children.Add(U.Caption("For photos of documents, screens or signs taken at an angle: drag the 4 corners onto the corners of the object, then Apply. It is straightened into a rectangle."));
        _perspBtn = U.Btn("Perspective crop…", () => { if (_perspMode) ApplyPerspective(); else StartPerspective(); }, MaterialIconKind.VectorSquare, accent: true);
        p.Children.Add(U.Wrap(_perspBtn, U.Btn("Cancel", CancelPerspective), U.Btn("Reset corners", ResetPerspective), U.Btn("Remove", () => Push(_live with { Perspective = null, Crop = null }))).Also(w => { foreach (var c in w.Children) c.Margin = new Thickness(0, 0, 6, 6); }));
        p.Children.Add(U.Separator());
        p.Children.Add(U.Text("Rotate and flip", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
        p.Children.Add(U.Wrap(
            U.IconButton(MaterialIconKind.RotateLeft, "Rotate left 90°", () => Push(_live with { Turns = (_live.Turns + 3) % 4, Crop = null, Perspective = null })),
            U.IconButton(MaterialIconKind.RotateRight, "Rotate right 90°", () => Push(_live with { Turns = (_live.Turns + 1) % 4, Crop = null, Perspective = null })),
            U.IconButton(MaterialIconKind.FlipHorizontal, "Flip horizontally", () => Push(_live with { FlipH = !_live.FlipH })),
            U.IconButton(MaterialIconKind.FlipVertical, "Flip vertically", () => Push(_live with { FlipV = !_live.FlipV }))));
        Slide("Straighten", -45, 45, s => s.Angle, (s, v) => s with { Angle = (float)Math.Round(v, 1) }, p, "°");
        p.Children.Add(U.Caption("Straightening and transforming leave transparent corners; crop them off afterwards."));
        return p;
    }

    // ------------------------------------------------------------------ crop ratios (built-in + saved)

    const string AddRatioItem = "Add custom ratio…";
    Button _saveRatio = null!;
    TextBlock _ratioNote = null!;
    WrapPanel _savedRatios = null!;
    bool _fillingRatios;

    /// <summary>The ratio list: built-in ratios, then saved ones, then "Add custom ratio…".</summary>
    public List<string> RatioNames()
    {
        var names = CropMath.Presets.Where(p => p.Name != "Custom").Select(p => p.Name).ToList();
        names.AddRange(AppHost.Settings.CustomCropRatios);
        names.Add(AddRatioItem);
        return names;
    }

    void FillRatios(string select)
    {
        _fillingRatios = true;
        var names = RatioNames();
        _aspectBox.ItemsSource = names;
        _aspectBox.SelectedIndex = Math.Max(0, names.IndexOf(select));
        _fillingRatios = false;
        _savedRatios.Children.Clear();
        foreach (var r in AppHost.Settings.CustomCropRatios)
        {
            var name = r;
            var pick = new Button { Content = name, Padding = new Thickness(8, 3), FontSize = 12, BorderThickness = new Thickness(0) };
            Avalonia.Automation.AutomationProperties.SetName(pick, "Use ratio " + name);
            pick.Click += (_, _) => _aspectBox.SelectedItem = name;
            var x = U.IconButton(MaterialIconKind.Close, "Remove ratio " + name, () => RemoveCustomRatio(name), 12);
            x.Padding = new Thickness(4);
            var chip = new Border
            {
                CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(2, 0, 2, 0),
                Background = new SolidColorBrush(Color.FromArgb(0x26, 0x80, 0x80, 0x80)),
                Child = U.Row(0, pick, x),
            };
            _savedRatios.Children.Add(chip);
        }
        _savedRatios.IsVisible = _savedRatios.Children.Count > 0;
        RatioChanged();
    }

    void RatioChanged()
    {
        if (_aspectBox == null || _fillingRatios) return;
        var name = _aspectBox.SelectedItem as string ?? "Free";
        var adding = name == AddRatioItem;
        _customRatio.IsVisible = adding;
        if (adding)
        {
            var w = (int)(_ratioW.Value ?? 1); var h = (int)Math.Max(1, _ratioH.Value ?? 1);
            _ratioNote.Text = w >= 1 && h >= 1 ? $"Will be saved as {CropMath.RatioName(w, h)}" : "";
        }
        _cropAspect = name switch
        {
            "Free" => null,
            "Original" => _fullW / (double)_fullH,
            AddRatioItem => (double)(_ratioW.Value ?? 1) / (double)Math.Max(1, _ratioH.Value ?? 1),
            _ => CropMath.ParseRatio(name) is { } r ? r.W / (double)r.H : null,
        };
        if (_cropMode) { FitAspect(); DrawCrop(); }
    }

    /// <summary>Saves the Width × Height typed in as a ratio and selects it. Returns the error, if any.</summary>
    public string? SaveCustomRatio()
    {
        var list = AppHost.Settings.CustomCropRatios;
        if (!CropMath.TryAddRatio(list, (int)(_ratioW.Value ?? 0), (int)(_ratioH.Value ?? 0), out var name, out var error))
        {
            _ratioNote.Text = error;
            // a duplicate is still useful: select the existing one
            if (RatioNames().Contains(name)) { FillRatios(name); _ratioNote.Text = error; }
            return error;
        }
        AppHost.SaveSettings();
        FillRatios(name);
        Toast.Show($"Saved crop ratio {name}.");
        return null;
    }

    public void RemoveCustomRatio(string name)
    {
        if (!AppHost.Settings.CustomCropRatios.Remove(name)) return; // built-in ratios can't be removed
        AppHost.SaveSettings();
        var current = _aspectBox.SelectedItem as string ?? "Free";
        FillRatios(current == name ? "Free" : current);
    }

    public string CurrentRatio => _aspectBox.SelectedItem as string ?? "";
    public double? CropAspect => _cropAspect;

    Control TransformTab()
    {
        var p = U.Col(10);
        p.Children.Add(U.Text("Free transform", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
        Slide("Skew horizontally", -0.5, 0.5, s => s.SkewX, (s, v) => s with { SkewX = (float)Math.Round(v, 2) }, p);
        Slide("Skew vertically", -0.5, 0.5, s => s.SkewY, (s, v) => s with { SkewY = (float)Math.Round(v, 2) }, p);
        Slide("Stretch width", 0.5, 2, s => s.StretchX, (s, v) => s with { StretchX = (float)Math.Round(v, 2) }, p);
        Slide("Stretch height", 0.5, 2, s => s.StretchY, (s, v) => s with { StretchY = (float)Math.Round(v, 2) }, p);
        p.Children.Add(U.Separator());
        p.Children.Add(U.Text("Resize", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
        _rw = U.Number(0, 0, 30000); _rw.Watermark = "auto";
        _rh = U.Number(0, 0, 30000); _rh.Watermark = "auto";
        _rKeep = new CheckBox { Content = "Keep aspect ratio", IsChecked = true };
        p.Children.Add(U.Row(6, U.Text("W"), _rw, U.Text("H"), _rh));
        p.Children.Add(_rKeep);
        p.Children.Add(U.Wrap(
            U.Btn("Apply size", () =>
            {
                int? w = _rw.Value is > 0 ? (int)_rw.Value : null, h = _rh.Value is > 0 ? (int)_rh.Value : null;
                if (_rKeep.IsChecked == true && w != null && h != null) h = null; // one side drives the other
                Push(_live with { ResizeW = w, ResizeH = h });
            }, MaterialIconKind.Resize),
            U.Btn("50%", () => Half(0.5)), U.Btn("25%", () => Half(0.25)),
            U.Btn("Original size", () => Push(_live with { ResizeW = null, ResizeH = null }))).Also(w => { foreach (var c in w.Children) c.Margin = new Thickness(0, 0, 6, 6); }));
        p.Children.Add(U.Caption("The size applies after cropping. The preview shows the shape; the status line shows the final size."));
        return p;
        void Half(double k)
        {
            var size = ImageEdit.OutputSize(_live with { ResizeW = null, ResizeH = null }, _fullW, _fullH);
            Push(_live with { ResizeW = Math.Max(1, (int)Math.Round(size.Width * k)), ResizeH = null });
        }
    }

    Control AdjustTab()
    {
        var p = U.Col(10);
        p.Children.Add(U.Text("Light and colour", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
        Slide("Brightness", -100, 100, s => s.Brightness, (s, v) => s with { Brightness = (float)Math.Round(v) }, p);
        Slide("Contrast", -100, 100, s => s.Contrast, (s, v) => s with { Contrast = (float)Math.Round(v) }, p);
        Slide("Saturation", -100, 100, s => s.Saturation, (s, v) => s with { Saturation = (float)Math.Round(v) }, p);
        Slide("Warmth", -100, 100, s => s.Warmth, (s, v) => s with { Warmth = (float)Math.Round(v) }, p);
        p.Children.Add(U.Separator());
        p.Children.Add(U.Text("Looks", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
        var looks = U.Wrap();
        foreach (var f in Enum.GetValues<ImageFilter>())
        {
            var b = U.Btn(f == ImageFilter.None ? "None" : f.ToString(), () => Push(_live with { Filter = f }));
            b.Margin = new Thickness(0, 0, 6, 6);
            looks.Children.Add(b);
        }
        p.Children.Add(looks);
        return p;
    }

    // ------------------------------------------------------------------ crop box


    public void StartCrop()
    {
        if (_perspMode) CancelPerspective();
        Commit();
        _cropMode = true;
        _crop = _live.Crop ?? SKRect.Create(0.05f, 0.05f, 0.9f, 0.9f);
        FitAspect();
        _overlay.IsVisible = true;
        _cropBtn.Content = "Apply crop";
        Render();
    }

    public void ApplyCrop()
    {
        if (!_cropMode) return;
        _cropMode = false;
        _overlay.IsVisible = false;
        _cropBtn.Content = "Crop…";
        var full = _crop.Left <= 0.001f && _crop.Top <= 0.001f && _crop.Right >= 0.999f && _crop.Bottom >= 0.999f;
        Push(_live with { Crop = full ? null : _crop });
    }

    /// <summary>Self-test: where a crop handle ("tl", "t", …) or perspective corner ("p0"…"p3") is, in overlay coordinates.</summary>
    public Point HandlePoint(string handle)
    {
        var a = ImageArea();
        if (handle.StartsWith('p')) { var q = _quad.Points[handle[1] - '0']; return new Point(a.X + q.X * a.Width, a.Y + q.Y * a.Height); }
        var r = new Rect(a.X + _crop.Left * a.Width, a.Y + _crop.Top * a.Height, _crop.Width * a.Width, _crop.Height * a.Height);
        return handle switch
        {
            "tl" => r.TopLeft, "tr" => r.TopRight, "br" => r.BottomRight, "bl" => r.BottomLeft,
            "t" => new Point(r.Center.X, r.Top), "b" => new Point(r.Center.X, r.Bottom), "l" => new Point(r.Left, r.Center.Y), "r" => new Point(r.Right, r.Center.Y),
            _ => r.Center,
        };
    }
    public Control Overlay => _overlay;
    public SKSizeI CropPixelsNow => ImageEdit.CropPixels(_crop, ImageEdit.TransformedSize(_live with { Crop = null }, _fullW, _fullH).Width, ImageEdit.TransformedSize(_live with { Crop = null }, _fullW, _fullH).Height).Size;

    /// <summary>Self-test: choose a ratio preset by name ("Custom" uses <paramref name="w"/>:<paramref name="h"/>).</summary>
    public void SetRatio(string name, int w = 16, int h = 9)
    {
        _ratioW.Value = w; _ratioH.Value = h;
        _aspectBox.SelectedItem = name == "Custom" ? AddRatioItem : name;
    }

    /// <summary>Self-test: drag a crop handle by (dx, dy) screen pixels, as with the mouse (shift/alt as modifiers).</summary>
    public void DragHandle(string handle, double dx, double dy, bool shift = false, bool alt = false)
    {
        var a = ImageArea();
        _crop = CropMath.Drag(_crop, handle, (float)(dx / a.Width), (float)(dy / a.Height), RatioFor(_crop, shift), alt);
        DrawCrop();
    }

    /// <summary>Ratio in fraction space for the chosen preset, or the box's own shape when Shift is held with Free.</summary>
    float? RatioFor(SKRect start, bool shift)
    {
        var t = ImageEdit.TransformedSize(_live with { Crop = null }, _fullW, _fullH);
        if (_cropAspect is { } a) return (float)(a * t.Height / t.Width);
        return shift && start.Height > 0 ? start.Width / start.Height : null;
    }

    /// <summary>Self-test: set the crop box (fractions) while cropping.</summary>
    public void SetCropBox(SKRect r) { _crop = r; FitAspect(); DrawCrop(); }

    void CancelCrop()
    {
        if (!_cropMode) return;
        _cropMode = false;
        _overlay.IsVisible = false;
        _cropBtn.Content = "Crop…";
        Render();
    }

    void FitAspect()
    {
        if (_cropAspect is not { } a) return;
        var t = ImageEdit.TransformedSize(_live with { Crop = null }, _fullW, _fullH);
        // aspect in fraction space: (w·W)/(h·H) = a
        var fa = (float)(a * t.Height / t.Width);
        var cx = _crop.MidX; var cy = _crop.MidY;
        var w = _crop.Width; var h = w / fa;
        if (h > 1) { h = 1; w = h * fa; }
        if (w > 1) { w = 1; h = w / fa; }
        _crop = Clamp(SKRect.Create(cx - w / 2, cy - h / 2, w, h));
    }

    static SKRect Clamp(SKRect r)
    {
        var w = Math.Min(1, r.Width); var h = Math.Min(1, r.Height);
        var x = Math.Clamp(r.Left, 0, 1 - w); var y = Math.Clamp(r.Top, 0, 1 - h);
        return SKRect.Create(x, y, w, h);
    }

    void DrawCrop()
    {
        _overlay.Children.Clear();
        if (_perspMode) { var pa = ImageArea(); if (pa.Width > 0) DrawPerspective(pa); return; }
        if (!_cropMode) return;
        var a = ImageArea();
        if (a.Width <= 0) return;
        var r = new Rect(a.X + _crop.Left * a.Width, a.Y + _crop.Top * a.Height, _crop.Width * a.Width, _crop.Height * a.Height);
        var shade = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));
        void Box(double x, double y, double w, double h, IBrush fill)
        {
            var b = new Rectangle { Width = Math.Max(0, w), Height = Math.Max(0, h), Fill = fill, IsHitTestVisible = false };
            Canvas.SetLeft(b, x); Canvas.SetTop(b, y); _overlay.Children.Add(b);
        }
        Box(a.X, a.Y, a.Width, r.Y - a.Y, shade);
        Box(a.X, r.Bottom, a.Width, a.Bottom - r.Bottom, shade);
        Box(a.X, r.Y, r.X - a.X, r.Height, shade);
        Box(r.Right, r.Y, a.Right - r.Right, r.Height, shade);
        var frame = new Rectangle { Width = r.Width, Height = r.Height, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
        Canvas.SetLeft(frame, r.X); Canvas.SetTop(frame, r.Y); _overlay.Children.Add(frame);
        for (var i = 1; i <= 2; i++)
        {
            Box(r.X + r.Width * i / 3, r.Y, 1, r.Height, new SolidColorBrush(Color.FromArgb(0x80, 255, 255, 255)));
            Box(r.X, r.Y + r.Height * i / 3, r.Width, 1, new SolidColorBrush(Color.FromArgb(0x80, 255, 255, 255)));
        }
        foreach (var (x, y) in new[] { (r.X, r.Y), (r.Right, r.Y), (r.X, r.Bottom), (r.Right, r.Bottom) })
            Box(x - 6, y - 6, 12, 12, Brushes.White);
        // edge handles (middle of each side)
        Box(r.Center.X - 12, r.Y - 3, 24, 6, Brushes.White);
        Box(r.Center.X - 12, r.Bottom - 3, 24, 6, Brushes.White);
        Box(r.X - 3, r.Center.Y - 12, 6, 24, Brushes.White);
        Box(r.Right - 3, r.Center.Y - 12, 6, 24, Brushes.White);
        var size = ImageEdit.CropPixels(_crop, ImageEdit.TransformedSize(_live with { Crop = null }, _fullW, _fullH).Width, ImageEdit.TransformedSize(_live with { Crop = null }, _fullW, _fullH).Height);
        var label = new Border { Background = shade, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2), Child = new TextBlock { Text = $"{size.Width} × {size.Height}", Foreground = Brushes.White, FontSize = 12 }, IsHitTestVisible = false };
        Canvas.SetLeft(label, r.X + 6); Canvas.SetTop(label, Math.Max(a.Y, r.Y - 26)); _overlay.Children.Add(label);
    }

    static Cursor? CursorFor(string? h) => h switch
    {
        "tl" => new Cursor(StandardCursorType.TopLeftCorner), "br" => new Cursor(StandardCursorType.BottomRightCorner),
        "tr" => new Cursor(StandardCursorType.TopRightCorner), "bl" => new Cursor(StandardCursorType.BottomLeftCorner),
        "t" => new Cursor(StandardCursorType.TopSide), "b" => new Cursor(StandardCursorType.BottomSide),
        "l" => new Cursor(StandardCursorType.LeftSide), "r" => new Cursor(StandardCursorType.RightSide),
        "move" => new Cursor(StandardCursorType.SizeAll), _ => new Cursor(StandardCursorType.Cross),
    };

    void WireCrop()
    {
        string? mode = null; Point start = default; SKRect startRect = default;
        SKRect Screen(Rect a) => SKRect.Create((float)(a.X + _crop.Left * a.Width), (float)(a.Y + _crop.Top * a.Height), (float)(_crop.Width * a.Width), (float)(_crop.Height * a.Height));
        _overlay.PointerPressed += (_, e) =>
        {
            if (!_cropMode) return;
            var a = ImageArea(); if (a.Width <= 0) return;
            var p = e.GetPosition(_overlay);
            mode = CropMath.HitTest(Screen(a), (float)p.X, (float)p.Y) ?? "new";
            if (mode == "new") { _crop = SKRect.Create((float)Math.Clamp((p.X - a.X) / a.Width, 0, 0.98), (float)Math.Clamp((p.Y - a.Y) / a.Height, 0, 0.98), 0.001f, 0.001f); mode = "br"; }
            start = p; startRect = _crop;
            e.Pointer.Capture(_overlay);
            e.Handled = true;
        };
        _overlay.PointerMoved += (_, e) =>
        {
            if (!_cropMode) return;
            var a = ImageArea(); if (a.Width <= 0) return;
            var p = e.GetPosition(_overlay);
            if (mode == null) { _overlay.Cursor = CursorFor(CropMath.HitTest(Screen(a), (float)p.X, (float)p.Y)); return; }
            var dx = (float)((p.X - start.X) / a.Width); var dy = (float)((p.Y - start.Y) / a.Height);
            var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
            _crop = mode == "move"
                ? Clamp(SKRect.Create(startRect.Left + dx, startRect.Top + dy, startRect.Width, startRect.Height))
                : CropMath.Drag(startRect, mode, dx, dy, RatioFor(startRect, shift), alt);
            DrawCrop();
        };
        _overlay.PointerReleased += (_, e) => { if (mode == null) return; mode = null; e.Pointer.Capture(null); };
        _overlay.DoubleTapped += (_, _) => { if (_cropMode) ApplyCrop(); else if (_perspMode) ApplyPerspective(); };
    }

    // ------------------------------------------------------------------ perspective crop

    public void StartPerspective()
    {
        if (_cropMode) CancelCrop();
        Commit();
        _perspMode = true;
        _quad = _live.Perspective ?? PerspQuad.Full;
        if (_quad.IsFull) _quad = new PerspQuad(new SKPoint(0.08f, 0.08f), new SKPoint(0.92f, 0.08f), new SKPoint(0.92f, 0.92f), new SKPoint(0.08f, 0.92f));
        _overlay.IsVisible = true;
        _overlay.Cursor = new Cursor(StandardCursorType.Cross);
        _perspBtn.Content = "Apply perspective";
        Render();
    }

    public void SetQuad(PerspQuad q) { _quad = q; DrawCrop(); }

    public bool ApplyPerspective()
    {
        if (!_perspMode) return false;
        if (!_quad.IsConvex)
        {
            Toast.Show("The corners cross or fold over. Put each one on its own corner (top-left, top-right, bottom-right, bottom-left).", error: true);
            return false;
        }
        _perspMode = false;
        _overlay.IsVisible = false;
        _perspBtn.Content = "Perspective crop…";
        Push(_live with { Perspective = _quad.IsFull ? null : _quad, Crop = null });
        return true;
    }

    public void CancelPerspective()
    {
        if (!_perspMode) return;
        _perspMode = false;
        _overlay.IsVisible = false;
        _perspBtn.Content = "Perspective crop…";
        Render();
    }

    void ResetPerspective()
    {
        if (!_perspMode) { Push(_live with { Perspective = null, Crop = null }); return; }
        _quad = PerspQuad.Full;
        DrawCrop();
    }

    void DrawPerspective(Rect a)
    {
        var pts = _quad.Points.Select(q => new Point(a.X + q.X * a.Width, a.Y + q.Y * a.Height)).ToArray();
        var geo = new PathGeometry { FillRule = FillRule.EvenOdd };
        var outer = new PathFigure { StartPoint = a.TopLeft, IsClosed = true };
        outer.Segments!.Add(new LineSegment { Point = a.TopRight }); outer.Segments.Add(new LineSegment { Point = a.BottomRight }); outer.Segments.Add(new LineSegment { Point = a.BottomLeft });
        var inner = new PathFigure { StartPoint = pts[0], IsClosed = true };
        for (var i = 1; i < 4; i++) inner.Segments!.Add(new LineSegment { Point = pts[i] });
        geo.Figures!.Add(outer); geo.Figures.Add(inner);
        _overlay.Children.Add(new Avalonia.Controls.Shapes.Path { Data = geo, Fill = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), IsHitTestVisible = false });
        var ok = _quad.IsConvex;
        var line = new Polygon { Points = pts.ToList(), Stroke = ok ? Brushes.White : Brushes.OrangeRed, StrokeThickness = 2, IsHitTestVisible = false };
        _overlay.Children.Add(line);
        for (var i = 0; i < 4; i++)
        {
            var dot = new Ellipse { Width = 16, Height = 16, Fill = new SolidColorBrush(Color.Parse("#FF0078D4")), Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
            Canvas.SetLeft(dot, pts[i].X - 8); Canvas.SetTop(dot, pts[i].Y - 8);
            _overlay.Children.Add(dot);
        }
        var size = _quad.OutputSize(ImageEdit.GeometrySize(_live, _fullW, _fullH).Width, ImageEdit.GeometrySize(_live, _fullW, _fullH).Height);
        var label = new Border { Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2), IsHitTestVisible = false,
            Child = new TextBlock { Text = ok ? $"Straightens to {size.Width} × {size.Height}" : "Corners cross: fix before applying", Foreground = Brushes.White, FontSize = 12 } };
        Canvas.SetLeft(label, a.X + 6); Canvas.SetTop(label, a.Y + 6);
        _overlay.Children.Add(label);
    }

    void WirePerspective()
    {
        var drag = -1;
        _overlay.PointerPressed += (_, e) =>
        {
            if (!_perspMode) return;
            var a = ImageArea(); if (a.Width <= 0) return;
            var p = e.GetPosition(_overlay);
            var pts = _quad.Points;
            var best = -1; var bestD = 22.0;
            for (var i = 0; i < 4; i++)
            {
                var d = Math.Sqrt(Math.Pow(a.X + pts[i].X * a.Width - p.X, 2) + Math.Pow(a.Y + pts[i].Y * a.Height - p.Y, 2));
                if (d < bestD) { best = i; bestD = d; }
            }
            drag = best;
            if (drag >= 0) { e.Pointer.Capture(_overlay); e.Handled = true; }
        };
        _overlay.PointerMoved += (_, e) =>
        {
            if (!_perspMode || drag < 0) return;
            var a = ImageArea(); if (a.Width <= 0) return;
            var p = e.GetPosition(_overlay);
            _quad = _quad.With(drag, new SKPoint((float)Math.Clamp((p.X - a.X) / a.Width, 0, 1), (float)Math.Clamp((p.Y - a.Y) / a.Height, 0, 1)));
            DrawCrop();
        };
        _overlay.PointerReleased += (_, e) => { if (drag < 0) return; drag = -1; e.Pointer.Capture(null); };
    }

    // ------------------------------------------------------------------ output

    /// <summary>Applies the edits to the full-size picture and encodes it in <paramref name="fmt"/> (default: the source's format).</summary>
    public async Task<(byte[] Data, ImageFormat Format, int W, int H)> RenderFull(ImageFormat? fmt = null)
    {
        if (_cropMode) ApplyCrop();
        if (_perspMode) ApplyPerspective();
        Commit();
        var state = _live;
        var whole = ExportWholeCanvas;
        var f = fmt ?? (ImageTools.FormatOf(_path) == ImageFormat.Bmp ? ImageFormat.Png : ImageTools.FormatOf(_path));
        return await Task.Run(() =>
        {
            using var full = ImageTools.Load(_path);
            using var picture = ImageEdit.Apply(full, state);
            // layers are flattened only here: the original file and the layer list stay as they are
            using var edited = WithLayers(picture, state, whole);
            // transparent corners (straighten / skew) or a removed background need a format with transparency
            if (f is ImageFormat.Jpeg or ImageFormat.Bmp && (ExportNeedsAlpha(state) || whole && edited.Width * edited.Height != picture.Width * picture.Height || state.HasGeometry && (state.Angle != 0 || state.SkewX != 0 || state.SkewY != 0))) f = ImageFormat.Png;
            return (ImageTools.Encode(edited, f, f == ImageFormat.Png ? 100 : 92), f, edited.Width, edited.Height);
        });
    }

    /// <summary>Saves a copy next to the original ("photo_edited.jpg"), adds it to the Image tool's list, returns its path.</summary>
    public async Task<string> SaveCopy(string? dest)
    {
        var (data, f, w, h) = await RenderFull(dest == null ? null : ImageTools.FormatOf(dest));
        var outPath = dest ?? ImageTools.UniqueOutput(_path, "_edited", ImageTools.Extension(f));
        await File.WriteAllBytesAsync(outPath, data);
        ImageQueue.Add(new[] { outPath });
        Toast.Show($"Saved {System.IO.Path.GetFileName(outPath)} ({w} × {h}, {Bytes.Format(data.Length)}).");
        LastSaved = outPath;
        return outPath;
    }

    public string? LastSaved { get; private set; }

    async Task SaveAsPicker()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = System.IO.Path.GetFileNameWithoutExtension(_path) + "_edited" + System.IO.Path.GetExtension(_path),
            FileTypeChoices = new[]
            {
                new FilePickerFileType("PNG image") { Patterns = new[] { "*.png" } },
                new FilePickerFileType("JPEG image") { Patterns = new[] { "*.jpg" } },
                new FilePickerFileType("WebP image") { Patterns = new[] { "*.webp" } },
                new FilePickerFileType("BMP image") { Patterns = new[] { "*.bmp" } },
            },
        });
        if (file?.TryGetLocalPath() is { } dest) await SaveCopy(dest);
    }

    async Task CopyResult()
    {
        var (data, f, _, _) = await RenderFull(ImageFormat.Png);
        await ImageQueue.CopyImageAsync(data, "Edited picture");
    }
}
