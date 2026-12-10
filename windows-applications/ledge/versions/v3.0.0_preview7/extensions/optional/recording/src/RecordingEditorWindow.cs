using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Material.Icons;
using SkiaSharp;

namespace Ledge.App.Ui;

/// <summary>
/// Screen recording 1.1.0: edit a recording. Trim (drag the two handles to cut the start and the end) and Capture frame
/// (saves the picture at the playhead as PNG next to the video and copies it). More tools can be added here later.
/// </summary>
public sealed class RecordingEditorWindow : Window
{
    public static RecordingEditorWindow? Last { get; private set; }
    public static RecordingEditorWindow Open(string path)
    {
        Last?.Close();
        var w = new RecordingEditorWindow(path);
        Last = w;
        w.Closed += (_, _) => { if (Last == w) Last = null; };
        w.Show(); w.Activate();
        return w;
    }

    readonly string _path;
    TimeSpan _length, _start, _end, _pos;
    int _vw = 1280, _vh = 720;
    readonly Image _preview = new() { Stretch = Stretch.Uniform, MaxHeight = 340 };
    readonly TextBlock _time = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
    readonly TextBlock _startText = U.Caption(""), _endText = U.Caption(""), _lenText = U.Caption("");
    readonly TextBlock _status = U.Caption("");
    readonly WrapPanel _shots = new() { ItemSpacing = 8, LineSpacing = 8 };
    readonly TextBlock _shotsTitle = new() { FontSize = 11, FontWeight = FontWeight.SemiBold, Opacity = 0.7, Text = "CAPTURED FRAMES (0)" };
    readonly Timeline _timeline;
    readonly Button _play;
    readonly DispatcherTimer _player = new() { Interval = TimeSpan.FromMilliseconds(200) };
    bool _busy, _loaded;
    TimeSpan? _wanted;
    public int FramesCaptured { get; private set; }
    public string? LastSaved { get; private set; }

    RecordingEditorWindow(string path)
    {
        _path = path;
        Title = "Edit recording - Ledge";
        Icon = App.Bar?.Icon;
        Width = 760; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _timeline = new Timeline(this) { Height = 56 };
        AutomationProperties.SetName(_timeline, "Timeline");
        _play = U.Btn("", TogglePlay, MaterialIconKind.Play, accent: true);
        AutomationProperties.SetName(_play, "Play");
        Button B(string text, string name, MaterialIconKind icon, Action a, bool accent = false) { var b = U.Btn(text, a, icon, accent); AutomationProperties.SetName(b, name); return b; }
        var capture = U.BtnAsync("Capture frame", CaptureAsync, MaterialIconKind.CameraOutline);
        AutomationProperties.SetName(capture, "Capture frame");
        var controls = new DockPanel();
        var right = U.Row(6, B("Frame", "Previous frame", MaterialIconKind.ChevronLeft, () => Seek(_pos - Frame)), B("Frame", "Next frame", MaterialIconKind.ChevronRight, () => Seek(_pos + Frame)), capture);
        DockPanel.SetDock(right, Dock.Right);
        controls.Children.Add(right);
        controls.Children.Add(U.Row(10, _play, _time));
        var times = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
        _lenText.HorizontalAlignment = HorizontalAlignment.Center; _endText.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(_lenText, 1); Grid.SetColumn(_endText, 2);
        times.Children.Add(_startText); times.Children.Add(_lenText); times.Children.Add(_endText);
        var saveNew = U.BtnAsync("Save as a new video", () => SaveAsync(replace: false), MaterialIconKind.ContentSaveOutline);
        saveNew.Classes.Add("accent");
        AutomationProperties.SetName(saveNew, "Save as a new video");
        var replace = U.BtnAsync("Replace the original", () => SaveAsync(replace: true), MaterialIconKind.FileReplaceOutline);
        AutomationProperties.SetName(replace, "Replace the original");
        var previewBox = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(8), ClipToBounds = true, MinHeight = 200, Child = _preview };
        Content = new ScrollViewer
        {
            Content = U.Col(10,
                previewBox, controls, _timeline, times,
                _shotsTitle, _shots,
                U.Caption("Each frame is saved as a PNG next to the recording and copied. Click one to open it."),
                new TextBlock { Text = "SAVE", FontSize = 11, FontWeight = FontWeight.SemiBold, Opacity = 0.7 },
                U.Wrap(saveNew, replace, B("Cancel", "Cancel", MaterialIconKind.Close, Close)),
                U.Caption("Saving keeps the sound. The original stays unless you choose Replace (it then goes to the Recycle Bin)."),
                _status).Also(c => c.Margin = new Thickness(14)),
        };
        _player.Tick += (_, _) => { if (_pos + TimeSpan.FromMilliseconds(200) >= _end) { Stop(); Seek(_end); } else Seek(_pos + TimeSpan.FromMilliseconds(200)); };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Space) { TogglePlay(); e.Handled = true; }
            else if (e.Key == Key.Left) { Seek(_pos - Frame); e.Handled = true; }
            else if (e.Key == Key.Right) { Seek(_pos + Frame); e.Handled = true; }
        };
        Closed += (_, _) => _player.Stop();
        Opened += async (_, _) => await U.SafeAsync(LoadAsync);
    }

    static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(40);
    public TimeSpan Length => _length;
    public TimeSpan Start { get => _start; set { _start = Clamp(value, TimeSpan.Zero, _end - TimeSpan.FromMilliseconds(500)); Changed(); } }
    public TimeSpan End { get => _end; set { _end = Clamp(value, _start + TimeSpan.FromMilliseconds(500), _length); Changed(); } }
    public TimeSpan Position => _pos;
    public bool Loaded => _loaded;
    static TimeSpan Clamp(TimeSpan v, TimeSpan lo, TimeSpan hi) => v < lo ? lo : v > hi ? hi : v;
    static string F(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 100}";

    async Task LoadAsync()
    {
        _status.Text = "Opening the video…";
        (_length, _vw, _vh) = await VideoEdit.InfoAsync(_path);
        _start = TimeSpan.Zero; _end = _length;
        _loaded = true;
        _status.Text = "";
        Changed();
        Seek(TimeSpan.Zero);
        // the strip of small pictures under the timeline
        var strip = new List<Bitmap>();
        for (var i = 0; i < 10; i++)
        {
            var t = TimeSpan.FromTicks(_length.Ticks * (2 * i + 1) / 20);
            try { strip.Add(new Bitmap(new MemoryStream(await VideoEdit.FrameAsync(_path, t, 128, Math.Max(2, 128 * _vh / Math.Max(1, _vw)))))); } catch { }
        }
        _timeline.Strip = strip;
        _timeline.InvalidateVisual();
    }

    void Changed()
    {
        _startText.Text = "Start " + F(_start);
        _endText.Text = "End " + F(_end);
        _lenText.Text = $"New length {F(_end - _start)} (was {F(_length)})";
        _time.Text = $"{F(_pos)} / {F(_length)}";
        _timeline.InvalidateVisual();
    }

    public void Seek(TimeSpan t)
    {
        _pos = Clamp(t, TimeSpan.Zero, _length);
        Changed();
        _wanted = _pos;
        if (!_busy) _ = ShowFrameAsync();
    }

    async Task ShowFrameAsync()
    {
        _busy = true;
        try
        {
            while (_wanted is { } t)
            {
                _wanted = null;
                var w = Math.Min(_vw, 960); var h = Math.Max(2, w * _vh / Math.Max(1, _vw));
                try { _preview.Source = new Bitmap(new MemoryStream(await VideoEdit.FrameAsync(_path, t, w, h))); }
                catch (Exception ex) { _status.Text = "Couldn't show that moment: " + ex.Message; }
            }
        }
        finally { _busy = false; }
    }

    void TogglePlay()
    {
        if (_player.IsEnabled) { Stop(); return; }
        if (_pos >= _end - Frame || _pos < _start) Seek(_start);
        _player.Start();
        _play.Content = U.Icon(MaterialIconKind.Pause, 16);
        AutomationProperties.SetName(_play, "Pause");
    }

    void Stop()
    {
        _player.Stop();
        _play.Content = U.Icon(MaterialIconKind.Play, 16);
        AutomationProperties.SetName(_play, "Play");
    }

    public async Task CaptureAsync()
    {
        var at = _pos;
        var bytes = await VideoEdit.FrameAsync(_path, at, _vw, _vh);
        byte[] png;
        using (var bmp = SKBitmap.Decode(bytes)) using (var img = SKImage.FromBitmap(bmp)) using (var data = img.Encode(SKEncodedImageFormat.Png, 100)) png = data.ToArray();
        var name = $"{Path.GetFileNameWithoutExtension(_path)} at {(int)at.TotalMinutes}m{at.Seconds:00}.{at.Milliseconds / 100}s.png";
        var file = Path.Combine(Path.GetDirectoryName(_path)!, name);
        await File.WriteAllBytesAsync(file, png);
        FramesCaptured++;
        _ = Ledge.App.Ui.Images.ImageQueue.CopyImageAsync(png, "Video frame");
        var thumb = new Image { Width = 112, Height = 63, Stretch = Stretch.UniformToFill, Source = new Bitmap(new MemoryStream(png)) };
        var tile = new Button { Padding = new Thickness(0), Background = Brushes.Transparent, Content = U.Col(2, new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = thumb }, U.Caption(F(at)).Also(c => c.HorizontalAlignment = HorizontalAlignment.Center)) };
        ToolTip.SetTip(tile, file);
        AutomationProperties.SetName(tile, "Frame at " + F(at));
        tile.Click += (_, _) => AppHost.Platform.Open(file);
        _shots.Children.Add(tile);
        _shotsTitle.Text = $"CAPTURED FRAMES ({_shots.Children.Count})";
        _status.Text = "Saved and copied: " + name;
    }

    public async Task SaveAsync(bool replace)
    {
        if (!_loaded) return;
        Stop();
        var dir = Path.GetDirectoryName(_path)!;
        var baseName = Path.GetFileNameWithoutExtension(_path);
        string output;
        if (replace) output = Path.Combine(dir, baseName + " (saving).mp4");
        else
        {
            output = Path.Combine(dir, baseName + " (trimmed).mp4");
            for (var i = 2; File.Exists(output); i++) output = Path.Combine(dir, $"{baseName} (trimmed {i}).mp4");
        }
        _status.Text = "Saving… 0%";
        IsEnabled = false;
        try
        {
            await VideoEdit.TrimAsync(_path, _start, _end, output, new Progress<double>(p => _status.Text = $"Saving… {p * 100:0}%"));
            if (replace)
            {
                AppHost.Platform.Recycle(_path);
                File.Move(output, _path);
                output = _path;
            }
            LastSaved = output;
            RecordingService.NotifyChanged();
            Toast.Show(replace ? "Recording replaced (the old one is in the Recycle Bin)" : "Saved " + Path.GetFileName(output));
            var len = _end - _start;
            Close();
            RecordingDoneWindow.Show(output, len, null);
        }
        catch (Exception ex)
        {
            try { if (File.Exists(output) && output != _path) File.Delete(output); } catch { }
            _status.Text = "Couldn't save: " + ex.Message;
        }
        finally { IsEnabled = true; }
    }

    /// <summary>The bar under the picture: small pictures, the kept part between two yellow handles, and the playhead.</summary>
    sealed class Timeline : Control
    {
        readonly RecordingEditorWindow _w;
        public List<Bitmap> Strip { get; set; } = new();
        int _drag; // 0 none, 1 start, 2 end, 3 playhead
        public Timeline(RecordingEditorWindow w) { _w = w; Cursor = new Cursor(StandardCursorType.Hand); Focusable = true; }

        double X(TimeSpan t) => _w._length.Ticks == 0 ? 0 : Bounds.Width * t.Ticks / _w._length.Ticks;
        TimeSpan T(double x) => TimeSpan.FromTicks((long)(_w._length.Ticks * Math.Clamp(x / Math.Max(1, Bounds.Width), 0, 1)));

        public override void Render(DrawingContext c)
        {
            var b = new Rect(Bounds.Size);
            var inner = new Rect(0, 8, b.Width, b.Height - 16);
            c.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1f, 0x24, 0x30)), null, inner, 8, 8);
            if (Strip.Count > 0)
            {
                var cw = inner.Width / Strip.Count;
                for (var i = 0; i < Strip.Count; i++) c.DrawImage(Strip[i], new Rect(i * cw, inner.Y, cw, inner.Height));
            }
            var shade = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));
            double xs = X(_w._start), xe = X(_w._end), xp = X(_w._pos);
            c.DrawRectangle(shade, null, new Rect(0, inner.Y, xs, inner.Height));
            c.DrawRectangle(shade, null, new Rect(xe, inner.Y, Math.Max(0, b.Width - xe), inner.Height));
            var amber = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
            c.DrawRectangle(null, new Pen(amber, 3), new Rect(xs, 4, Math.Max(0, xe - xs), b.Height - 8), 8, 8);
            c.DrawRectangle(amber, null, new Rect(xs - 5, 2, 10, b.Height - 4), 4, 4);
            c.DrawRectangle(amber, null, new Rect(xe - 5, 2, 10, b.Height - 4), 4, 4);
            c.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(0x0a, 0x64, 0xc8)), 1), new Rect(xp - 1, 0, 2, b.Height));
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            var x = e.GetPosition(this).X;
            _drag = Math.Abs(x - X(_w._start)) < 12 ? 1 : Math.Abs(x - X(_w._end)) < 12 ? 2 : 3;
            Move(x);
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e) { if (_drag != 0) Move(e.GetPosition(this).X); }
        protected override void OnPointerReleased(PointerReleasedEventArgs e) { _drag = 0; e.Pointer.Capture(null); }

        void Move(double x)
        {
            var t = T(x);
            if (_drag == 1) { _w.Start = t; _w.Seek(_w._start); }
            else if (_drag == 2) { _w.End = t; _w.Seek(_w._end); }
            else if (_drag == 3) _w.Seek(t);
        }
    }
}
