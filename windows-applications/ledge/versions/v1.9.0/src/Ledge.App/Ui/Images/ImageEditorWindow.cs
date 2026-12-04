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
/// Editing canvas: crop (drag the box or its corners, with aspect presets), rotate and flip, straighten, free transform
/// (skew and stretch), resize, brightness / contrast / saturation / warmth, and a few one-click looks. Undo and redo.
/// The preview works on a smaller copy; Save applies the same edits to the full-size picture.
/// </summary>
public sealed class ImageEditorWindow : Window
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
        Width = 1180; Height = 760; MinWidth = 760; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = App.Bar?.Icon;

        _renderTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Background, (_, _) => { _renderTimer!.Stop(); Render(); });
        _commitTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Background, (_, _) => { _commitTimer!.Stop(); Commit(); });

        _stage.Children.Add(_image);
        _stage.Children.Add(_overlay);
        _stage.SizeChanged += (_, _) => DrawCrop();
        WireCrop();

        var stageHost = new Border { Background = new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)), CornerRadius = new CornerRadius(8), Padding = new Thickness(16), Child = _stage, ClipToBounds = true };
        var tools = new TabControl { TabStripPlacement = Avalonia.Controls.Dock.Top, Width = 320 };
        tools.ItemsSource = new[]
        {
            new TabItem { Header = "Crop", FontSize = 13, Content = new ScrollViewer { Content = CropTab() } },
            new TabItem { Header = "Transform", FontSize = 13, Content = new ScrollViewer { Content = TransformTab() } },
            new TabItem { Header = "Adjust", FontSize = 13, Content = new ScrollViewer { Content = AdjustTab() } },
        };

        _undo = U.IconButton(MaterialIconKind.Undo, "Undo (Ctrl+Z)", () => DoUndo());
        _redo = U.IconButton(MaterialIconKind.Redo, "Redo (Ctrl+Y)", () => DoRedo());
        var top = U.Row(6, _undo, _redo, U.Btn("Reset all", () => { Push(new ImageEditState()); }, MaterialIconKind.Restore),
            new Border { Width = 16 },
            U.BtnAsync("Save copy", () => SaveCopy(null), MaterialIconKind.ContentSaveOutline, accent: true),
            U.BtnAsync("Save as…", SaveAsPicker, MaterialIconKind.ContentSaveEditOutline),
            U.BtnAsync("Copy", CopyResult, MaterialIconKind.ContentCopy));
        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        bottom.Children.Add(_status);

        var center = new DockPanel();
        DockPanel.SetDock(top, Avalonia.Controls.Dock.Top); top.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(bottom, Avalonia.Controls.Dock.Bottom);
        center.Children.Add(top); center.Children.Add(bottom); center.Children.Add(stageHost);
        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(tools, Avalonia.Controls.Dock.Left);
        tools.Margin = new Thickness(0, 0, 12, 0);
        root.Children.Add(tools); root.Children.Add(center);
        Content = root;

        KeyDown += (_, e) =>
        {
            var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (ctrl && e.Key == Key.Z) { DoUndo(); e.Handled = true; }
            else if (ctrl && e.Key == Key.Y) { DoRedo(); e.Handled = true; }
            else if (e.Key == Key.Enter && _cropMode) { ApplyCrop(); e.Handled = true; }
            else if (e.Key == Key.Escape && _cropMode) { CancelCrop(); e.Handled = true; }
        };
        Closed += (_, _) => _small.Dispose();
        Render();
    }

    // ------------------------------------------------------------------ state

    void Push(ImageEditState s) { _commitTimer.Stop(); History.Push(s); _live = History.Current; SyncControls(); Render(); }
    void Live(ImageEditState s) { _live = s; _renderTimer.Stop(); _renderTimer.Start(); _commitTimer.Stop(); _commitTimer.Start(); }
    void Commit() { if (_live != History.Current) History.Push(_live); UpdateButtons(); }
    public void DoUndo() { Commit(); if (History.Undo()) { _live = History.Current; SyncControls(); Render(); } }
    public void DoRedo() { if (History.Redo()) { _live = History.Current; SyncControls(); Render(); } }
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
        var shown = _cropMode ? _live with { Crop = null } : _live;
        using var bmp = ImageEdit.Apply(_small, shown, skipResize: true);
        _image.Source = ToAvalonia(bmp);
        var outSize = ImageEdit.OutputSize(_live, _fullW, _fullH);
        _status.Text = $"Original {_fullW} × {_fullH} px  ·  Output {outSize.Width} × {outSize.Height} px" + (_live.IsIdentity ? "  ·  no changes" : "  ·  " + Describe(_live));
        UpdateButtons();
        DrawCrop();
    }

    static string Describe(ImageEditState s)
    {
        var parts = new List<string>();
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
        var aspect = U.Combo(new[] { "Free", "Original", "1:1 square", "4:3", "3:2", "16:9", "9:16" }, "Free");
        aspect.SelectionChanged += (_, _) =>
        {
            _cropAspect = aspect.SelectedIndex switch { 1 => _fullW / (double)_fullH, 2 => 1, 3 => 4 / 3.0, 4 => 3 / 2.0, 5 => 16 / 9.0, 6 => 9 / 16.0, _ => null };
            if (_cropMode) { FitAspect(); DrawCrop(); }
        };
        p.Children.Add(U.Text("Crop", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
        p.Children.Add(U.Caption("Press Crop, drag the box or its corners, then press Apply (or Enter). Esc cancels."));
        p.Children.Add(U.Row(6, U.Text("Shape"), aspect));
        p.Children.Add(U.Wrap(_cropBtn, U.Btn("Cancel", CancelCrop), U.Btn("Remove crop", () => Push(_live with { Crop = null }))).Also(w => { foreach (var c in w.Children) c.Margin = new Thickness(0, 0, 6, 6); }));
        p.Children.Add(U.Separator());
        p.Children.Add(U.Text("Rotate and flip", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
        p.Children.Add(U.Wrap(
            U.IconButton(MaterialIconKind.RotateLeft, "Rotate left 90°", () => Push(_live with { Turns = (_live.Turns + 3) % 4, Crop = null })),
            U.IconButton(MaterialIconKind.RotateRight, "Rotate right 90°", () => Push(_live with { Turns = (_live.Turns + 1) % 4, Crop = null })),
            U.IconButton(MaterialIconKind.FlipHorizontal, "Flip horizontally", () => Push(_live with { FlipH = !_live.FlipH })),
            U.IconButton(MaterialIconKind.FlipVertical, "Flip vertically", () => Push(_live with { FlipV = !_live.FlipV }))));
        Slide("Straighten", -45, 45, s => s.Angle, (s, v) => s with { Angle = (float)Math.Round(v, 1) }, p, "°");
        p.Children.Add(U.Caption("Straightening and transforming leave transparent corners; crop them off afterwards."));
        return p;
    }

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

    Rect ImageArea()
    {
        if (_image.Source is not Bitmap b || _stage.Bounds.Width <= 0) return default;
        var cw = _stage.Bounds.Width; var ch = _stage.Bounds.Height;
        var k = Math.Min(cw / b.PixelSize.Width, ch / b.PixelSize.Height);
        var w = b.PixelSize.Width * k; var h = b.PixelSize.Height * k;
        return new Rect((cw - w) / 2, (ch - h) / 2, w, h);
    }

    public void StartCrop()
    {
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
        var size = ImageEdit.CropPixels(_crop, ImageEdit.TransformedSize(_live with { Crop = null }, _fullW, _fullH).Width, ImageEdit.TransformedSize(_live with { Crop = null }, _fullW, _fullH).Height);
        var label = new Border { Background = shade, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2), Child = new TextBlock { Text = $"{size.Width} × {size.Height}", Foreground = Brushes.White, FontSize = 12 }, IsHitTestVisible = false };
        Canvas.SetLeft(label, r.X + 6); Canvas.SetTop(label, Math.Max(a.Y, r.Y - 26)); _overlay.Children.Add(label);
    }

    void WireCrop()
    {
        string? mode = null; Point start = default; SKRect startRect = default;
        _overlay.PointerPressed += (_, e) =>
        {
            var a = ImageArea(); if (a.Width <= 0) return;
            var p = e.GetPosition(_overlay);
            var r = new Rect(a.X + _crop.Left * a.Width, a.Y + _crop.Top * a.Height, _crop.Width * a.Width, _crop.Height * a.Height);
            bool Near(double x, double y) => Math.Abs(p.X - x) <= 12 && Math.Abs(p.Y - y) <= 12;
            mode = Near(r.X, r.Y) ? "tl" : Near(r.Right, r.Y) ? "tr" : Near(r.X, r.Bottom) ? "bl" : Near(r.Right, r.Bottom) ? "br" : r.Contains(p) ? "move" : "new";
            if (mode == "new") { _crop = SKRect.Create((float)((p.X - a.X) / a.Width), (float)((p.Y - a.Y) / a.Height), 0.001f, 0.001f); mode = "br"; }
            start = p; startRect = _crop;
            e.Pointer.Capture(_overlay);
            e.Handled = true;
        };
        _overlay.PointerMoved += (_, e) =>
        {
            if (mode == null) return;
            var a = ImageArea(); if (a.Width <= 0) return;
            var p = e.GetPosition(_overlay);
            var dx = (float)((p.X - start.X) / a.Width); var dy = (float)((p.Y - start.Y) / a.Height);
            var r = startRect;
            const float min = 0.02f;
            _crop = mode switch
            {
                "move" => Clamp(SKRect.Create(r.Left + dx, r.Top + dy, r.Width, r.Height)),
                "tl" => new SKRect(Math.Clamp(r.Left + dx, 0, r.Right - min), Math.Clamp(r.Top + dy, 0, r.Bottom - min), r.Right, r.Bottom),
                "tr" => new SKRect(r.Left, Math.Clamp(r.Top + dy, 0, r.Bottom - min), Math.Clamp(r.Right + dx, r.Left + min, 1), r.Bottom),
                "bl" => new SKRect(Math.Clamp(r.Left + dx, 0, r.Right - min), r.Top, r.Right, Math.Clamp(r.Bottom + dy, r.Top + min, 1)),
                _ => new SKRect(r.Left, r.Top, Math.Clamp(r.Right + dx, r.Left + min, 1), Math.Clamp(r.Bottom + dy, r.Top + min, 1)),
            };
            if (mode != "move") FitAspect();
            DrawCrop();
        };
        _overlay.PointerReleased += (_, e) => { mode = null; e.Pointer.Capture(null); };
        _overlay.DoubleTapped += (_, _) => ApplyCrop();
    }

    // ------------------------------------------------------------------ output

    /// <summary>Applies the edits to the full-size picture and encodes it in <paramref name="fmt"/> (default: the source's format).</summary>
    public async Task<(byte[] Data, ImageFormat Format, int W, int H)> RenderFull(ImageFormat? fmt = null)
    {
        if (_cropMode) ApplyCrop();
        Commit();
        var state = _live;
        var f = fmt ?? (ImageTools.FormatOf(_path) == ImageFormat.Bmp ? ImageFormat.Png : ImageTools.FormatOf(_path));
        return await Task.Run(() =>
        {
            using var full = ImageTools.Load(_path);
            using var edited = ImageEdit.Apply(full, state);
            // transparent corners (straighten / skew) need a format with transparency
            if (f == ImageFormat.Jpeg && state.HasGeometry && (state.Angle != 0 || state.SkewX != 0 || state.SkewY != 0)) f = ImageFormat.Png;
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
