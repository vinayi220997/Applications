using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Ledge.App.Ui.Images;
using Ledge.Core;
using Material.Icons;
using SkiaSharp;

namespace Ledge.App.Ui;

public enum CaptureKind { Area, FullScreen }

/// <summary>Takes screenshots (whole desktop or a dragged area) and reads text from pictures.</summary>
public static class CaptureService
{
    static ScreenshotOptions SO => AppHost.Settings.Screenshot;
    static OcrOptions OO => AppHost.Settings.Ocr;

    static OcrHistory? _history;
    public static OcrHistory History => _history ??= new OcrHistory(AppPaths.File("ocr-history.json"));

    /// <summary>The whole desktop across all screens, in physical pixels.</summary>
    public static PixelRect VirtualScreen()
    {
        var screens = App.Bar?.Screens.All;
        if (screens == null || screens.Count == 0) return new PixelRect(0, 0, 1920, 1080);
        var r = screens[0].Bounds;
        foreach (var s in screens.Skip(1)) r = r.Union(s.Bounds);
        return r;
    }

    /// <summary>Set by the self-test: the area to pick instead of waiting for a drag (null = wait for the user).</summary>
    public static Func<AreaOverlay, Task>? TestPicker;

    /// <summary>Closes Ledge's popups, waits the delay, captures; for an area, shows the frozen screen to drag a box on.
    /// Null if cancelled or capture failed (a message says which).</summary>
    public static async Task<SKBitmap?> CaptureAsync(CaptureKind kind, int? delaySeconds = null)
    {
        App.Bar?.OpenFlyout?.Hide();
        var delay = delaySeconds ?? SO.DelaySeconds;
        if (delay > 0) Toast.Show($"Capturing in {delay} s…", seconds: Math.Min(delay, 3));
        await Task.Delay(delay * 1000 + 300);   // let popups and the message fade out first
        var vs = VirtualScreen();
        var full = AppHost.Platform.CaptureScreen(vs);
        if (full == null) { Toast.Show("Ledge couldn't capture the screen.", error: true); return null; }
        if (kind == CaptureKind.FullScreen) return full;
        using (full)
        {
            var box = await AreaOverlay.PickAsync(full, vs);
            if (box is not { } b) return null;
            return Screenshots.Crop(full, b.X - vs.X, b.Y - vs.Y, b.Width, b.Height);
        }
    }

    /// <summary>Saves (if set to), copies (if set to) and shows the preview (if set to). Returns the saved path, if any.</summary>
    public static async Task<string?> TakeScreenshotAsync(CaptureKind kind, int? delaySeconds = null)
    {
        using var bmp = await CaptureAsync(kind, delaySeconds);
        if (bmp == null) return null;
        return await HandleScreenshot(bmp);
    }

    public static async Task<string?> HandleScreenshot(SKBitmap bmp)
    {
        string? path = null;
        if (SO.AutoSave)
        {
            try { path = Screenshots.Save(bmp, SO.FolderOrDefault, SO, DateTime.Now); }
            catch (Exception ex) { Toast.Show("Couldn't save the screenshot: " + ex.Message, error: true); }
        }
        if (SO.CopyToClipboard)
            await AppHost.Platform.SetClipboardImageAsync(ImageTools.Encode(bmp, ImageFormat.Png, 100), addToHistory: true);
        AppHost.Activity.Touch("screenshot");
        if (SO.ShowPreview) CapturePreviewWindow.Show(bmp.Copy(), path);
        else Toast.Show(path != null ? $"Saved {Path.GetFileName(path)}" + (SO.CopyToClipboard ? " and copied" : "") : SO.CopyToClipboard ? "Screenshot copied" : "Screenshot taken");
        ScreenshotSill.LastPanel?.RenderGallery();
        return path;
    }

    // ------------------------------------------------------------------ OCR

    public static IReadOnlyList<OcrLanguage> Languages()
    {
        try { return AppHost.Platform.OcrLanguages(); } catch { return Array.Empty<OcrLanguage>(); }
    }

    /// <summary>The languages to try, best guess first: your Windows display language, then the rest.</summary>
    static List<OcrLanguage> Ordered(IReadOnlyList<OcrLanguage> langs)
    {
        var ui = System.Globalization.CultureInfo.CurrentUICulture;
        bool Mine(OcrLanguage l) => l.Tag.Equals(ui.Name, StringComparison.OrdinalIgnoreCase) || l.Tag.StartsWith(ui.TwoLetterISOLanguageName + "-", StringComparison.OrdinalIgnoreCase)
                                    || l.Tag.Equals(ui.TwoLetterISOLanguageName, StringComparison.OrdinalIgnoreCase) || l.Tag.Equals(ui.ThreeLetterISOLanguageName, StringComparison.OrdinalIgnoreCase);
        return langs.OrderByDescending(Mine).ToList();
    }

    /// <summary>Reads the text in a picture. <paramref name="language"/> empty = the setting; with automatic detection,
    /// every installed language (up to 6) reads it and the most believable reading wins.</summary>
    public static async Task<OcrOutcome> ReadTextAsync(SKBitmap bmp, string? language = null)
    {
        var langs = Languages();
        if (langs.Count == 0) return new OcrOutcome { Error = OperatingSystem.IsWindows() ? "Windows has no OCR language installed. Add a language with its \"Optical character recognition\" feature in Windows Settings › Time & language." : "No OCR engine is installed." };
        language = string.IsNullOrEmpty(language) ? OO.Language : language;
        using var prepared = Screenshots.PrepareForOcr(bmp);
        OcrOutcome result;
        if (!string.IsNullOrEmpty(language) && langs.Any(l => l.Tag == language))
            result = await AppHost.Platform.RecognizeAsync(prepared, language);
        else if (OO.AutoDetect && langs.Count > 1)
        {
            var tries = new List<OcrOutcome>();
            foreach (var l in Ordered(langs).Take(6)) tries.Add(await AppHost.Platform.RecognizeAsync(prepared, l.Tag));
            result = OcrText.Best(tries);
            Log.Info("ocr auto: " + string.Join(", ", tries.Select(t => $"{t.Language} {OcrText.Score(t.Text):0.#}" + (t.Confidence is { } c ? $"/{c:0}%" : ""))));
        }
        else result = await AppHost.Platform.RecognizeAsync(prepared, Ordered(langs)[0].Tag);
        Log.Info($"ocr: {result.Engine} {result.Language} → {result.Lines} lines, {result.Text.Length} chars{(result.Error != null ? ", " + result.Error : "")}");
        if (result.Error != null) return result;
        return new OcrOutcome { Text = OcrText.Clean(result.Text, OO.KeepLineBreaks), Language = result.Language, Engine = result.Engine, Lines = result.Lines, Confidence = result.Confidence };
    }

    public static string LanguageName(string tag) => Languages().FirstOrDefault(l => l.Tag == tag)?.Name ?? tag;

    /// <summary>Reads text and opens the result window; the picture and text go to the history (if kept). </summary>
    public static async Task<OcrEntry?> ExtractAsync(SKBitmap bmp, string source, string? language = null)
    {
        Toast.Show("Reading text…", seconds: 2);
        var r = await ReadTextAsync(bmp, language);
        if (r.Error != null) { Toast.Show(r.Error, error: true, seconds: 8); return null; }
        string? img = null;
        try
        {
            Directory.CreateDirectory(OcrHistory.ImageDir);
            img = Path.Combine(OcrHistory.ImageDir, $"ocr-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
            File.WriteAllBytes(img, ImageTools.Encode(bmp, ImageFormat.Png, 100));
        }
        catch (Exception ex) { Log.Error("ocr image", ex); img = null; }
        var entry = new OcrEntry { Time = DateTime.Now, Text = r.Text, Language = r.Language, Source = source, ImagePath = img };
        if (OO.KeepHistory) History.Add(entry, OO.HistoryLimit);
        if (OO.AutoCopy && r.Text.Length > 0) await AppHost.Platform.SetClipboardTextAsync(r.Text, addToHistory: true);
        AppHost.Activity.Touch("ocr");
        ScreenTextWindow.Show(entry, r);
        if (r.Text.Length == 0) Toast.Show("No text found in that picture.");
        return entry;
    }

    public static async Task<OcrEntry?> ExtractFromScreenAsync(CaptureKind kind)
    {
        using var bmp = await CaptureAsync(kind, 0);
        return bmp == null ? null : await ExtractAsync(bmp, kind == CaptureKind.Area ? "Area" : "Full screen");
    }

    public static async Task<OcrEntry?> ExtractFromFileAsync(string path)
    {
        SKBitmap? bmp;
        try { bmp = ImageTools.Load(path); }
        catch (Exception ex) { Toast.Show("Can't open that picture: " + ex.Message, error: true); return null; }
        using (bmp) return await ExtractAsync(bmp, "Image file");
    }

    public static async Task<OcrEntry?> ExtractFromClipboardAsync()
    {
        var png = await AppHost.Platform.GetClipboardImageAsync();
        if (png == null) { Toast.Show("There's no picture on the clipboard.", error: true); return null; }
        using var bmp = SKBitmap.Decode(png);
        if (bmp == null) { Toast.Show("The clipboard picture couldn't be read.", error: true); return null; }
        return await ExtractAsync(bmp, "Clipboard");
    }

    public static IReadOnlyList<FilePickerFileType> ImageTypes => new[] { new FilePickerFileType("Pictures") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif" } } };

    public static Bitmap ToAvalonia(SKBitmap bmp)
    {
        using var ms = new MemoryStream(ImageTools.Encode(bmp, ImageFormat.Png, 100));
        return new Bitmap(ms);
    }

    /// <summary>Share sheet where Windows has one; otherwise the file is shown in its folder (or the text copied).</summary>
    public static async Task ShareAsync(TopLevel owner, IReadOnlyList<string> files, string? text, string title)
    {
        if (AppHost.Platform.Share(owner, files, text, title)) return;
        if (files.Count > 0) { AppHost.Platform.ShowInFolder(files[0]); Toast.Show("Sharing isn't available here, so the file is shown in its folder."); }
        else if (text != null) { await AppHost.Platform.SetClipboardTextAsync(text, addToHistory: true); Toast.Show("Sharing isn't available here, so the text was copied."); }
    }
}

/// <summary>The frozen desktop, dimmed, to drag a box on. Esc or right-click cancels.</summary>
public sealed class AreaOverlay : Window
{
    readonly PixelRect _vs;
    readonly Bitmap _image;
    Point? _a, _b;
    TaskCompletionSource<PixelRect?> _done = new();
    public static AreaOverlay? Current { get; private set; }
    public PixelRect? Result { get; private set; }

    public static async Task<PixelRect?> PickAsync(SKBitmap full, PixelRect vs)
    {
        var w = new AreaOverlay(full, vs);
        Current = w;
        w.Show();
        w.Activate();
        if (CaptureService.TestPicker is { } t) _ = Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => t(w));
        var r = await w._done.Task;
        Current = null;
        return r;
    }

    AreaOverlay(SKBitmap full, PixelRect vs)
    {
        _vs = vs;
        _image = CaptureService.ToAvalonia(full);
        SystemDecorations = SystemDecorations.None;
        Topmost = true; ShowInTaskbar = false; CanResize = false;
        Background = Brushes.Black;
        Title = "Select an area";
        Cursor = new Cursor(StandardCursorType.Cross);
        Position = vs.Position;
        Width = vs.Width; Height = vs.Height;   // corrected for scaling once opened
        Opened += (_, _) => { Width = vs.Width / RenderScaling; Height = vs.Height / RenderScaling; Position = vs.Position; };
        Content = new Surface(this);
        Closed += (_, _) => _done.TrySetResult(Result);
    }

    double Sc => RenderScaling > 0 ? RenderScaling : 1;

    /// <summary>The box so far, in physical screen px.</summary>
    public PixelRect? Box()
    {
        if (_a is not { } a || _b is not { } b) return null;
        var box = Screenshots.Box(a.X * Sc + _vs.X, a.Y * Sc + _vs.Y, b.X * Sc + _vs.X, b.Y * Sc + _vs.Y, (_vs.X, _vs.Y, _vs.Width, _vs.Height));
        return box is { } x ? new PixelRect(x.X, x.Y, x.W, x.H) : null;
    }

    public void Finish(PixelRect? r) { Result = r; _done.TrySetResult(r); Close(); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed) { Finish(null); return; }
        _a = _b = e.GetPosition(this);
        e.Pointer.Capture(this);
        InvalidateContent();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_a == null || e.Pointer.Captured != this) return;
        _b = e.GetPosition(this);
        InvalidateContent();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_a == null) return;
        _b = e.GetPosition(this);
        e.Pointer.Capture(null);
        var box = Box();
        if (box != null) Finish(box);
        else { _a = _b = null; InvalidateContent(); }   // a click: keep waiting for a drag
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape) Finish(null);
        else if (e.Key == Key.Enter) Finish(_vs);   // Enter takes the whole desktop
    }

    void InvalidateContent() => (Content as Control)?.InvalidateVisual();

    sealed class Surface : Control
    {
        readonly AreaOverlay _w;
        public Surface(AreaOverlay w) { _w = w; }
        public override void Render(DrawingContext ctx)
        {
            var all = new Rect(Bounds.Size);
            ctx.DrawImage(_w._image, all);
            var dim = new SolidColorBrush(Color.FromArgb(0x78, 0, 0, 0));
            Rect? sel = _w._a is { } a && _w._b is { } b ? new Rect(a, b).Normalize() : null;
            if (sel is not { } s) { ctx.DrawRectangle(dim, null, all); }
            else
            {
                ctx.DrawRectangle(dim, null, new Rect(0, 0, all.Width, s.Top));
                ctx.DrawRectangle(dim, null, new Rect(0, s.Bottom, all.Width, Math.Max(0, all.Height - s.Bottom)));
                ctx.DrawRectangle(dim, null, new Rect(0, s.Top, s.Left, s.Height));
                ctx.DrawRectangle(dim, null, new Rect(s.Right, s.Top, Math.Max(0, all.Width - s.Right), s.Height));
                ctx.DrawRectangle(null, new Pen(Brushes.White, 1.5), s);
                var label = new FormattedText($"{(int)Math.Round(s.Width * _w.Sc)} × {(int)Math.Round(s.Height * _w.Sc)}", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 12, Brushes.White);
                var ly = s.Top > 24 ? s.Top - 22 : s.Bottom + 4;
                ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xD0, 0x20, 0x20, 0x20)), null, new Rect(s.Left, ly, label.Width + 10, label.Height + 4), 3, 3);
                ctx.DrawText(label, new Point(s.Left + 5, ly + 2));
            }
            var hint = new FormattedText("Drag to select an area • Enter: whole screen • Esc: cancel", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 14, Brushes.White);
            var hr = new Rect((all.Width - hint.Width) / 2 - 12, 16, hint.Width + 24, hint.Height + 12);
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xC8, 0x20, 0x20, 0x20)), null, hr, 8, 8);
            ctx.DrawText(hint, new Point(hr.X + 12, hr.Y + 6));
        }
    }
}

/// <summary>A screenshot just taken (or picked from the gallery): save, copy, edit, read its text, share, delete.</summary>
public sealed class CapturePreviewWindow : Window
{
    public static CapturePreviewWindow? Last { get; private set; }
    static ScreenshotOptions SO => AppHost.Settings.Screenshot;
    SKBitmap _bmp;
    public string? FilePath { get; private set; }
    readonly TextBlock _info = U.Caption("");
    readonly Button _save;

    public static CapturePreviewWindow Show(SKBitmap bmp, string? path)
    {
        var w = new CapturePreviewWindow(bmp, path);
        Last = w;
        w.Closed += (_, _) => { if (Last == w) Last = null; };
        w.Show();
        w.Activate();
        return w;
    }

    public static void ShowFile(string path)
    {
        var bmp = ImageTools.Load(path);
        Show(bmp, path);
    }

    CapturePreviewWindow(SKBitmap bmp, string? path)
    {
        _bmp = bmp; FilePath = path;
        Title = "Screenshot - Ledge";
        Icon = App.Bar?.Icon;
        var maxW = 900.0; var maxH = 560.0;
        var k = Math.Min(1, Math.Min(maxW / bmp.Width, maxH / bmp.Height));
        Width = Math.Max(560, bmp.Width * k + 40); Height = Math.Max(300, bmp.Height * k + 140);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var img = new Image { Source = CaptureService.ToAvalonia(bmp), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };

        Button B(string text, string name, MaterialIconKind icon, Action a, bool accent = false) { var b = U.Btn(text, a, icon, accent); AutomationProperties.SetName(b, name); return b; }
        Button BA(string text, string name, MaterialIconKind icon, Func<Task> a) { var b = U.BtnAsync(text, a, icon); AutomationProperties.SetName(b, name); return b; }
        _save = B("Save", "Save", MaterialIconKind.ContentSave, Save, accent: true);
        var bar = U.Wrap(
            _save,
            BA("Save as…", "Save as", MaterialIconKind.ContentSaveEditOutline, SaveAs),
            BA("Copy", "Copy", MaterialIconKind.ContentCopy, async () => { await AppHost.Platform.SetClipboardImageAsync(ImageTools.Encode(_bmp, ImageFormat.Png, 100), addToHistory: true); Toast.Show("Screenshot copied"); }),
            B("Edit", "Edit", MaterialIconKind.ImageEditOutline, Edit),
            BA("Extract text", "Extract text", MaterialIconKind.TextRecognition, async () => await CaptureService.ExtractAsync(_bmp, "Screenshot")),
            BA("Share", "Share", MaterialIconKind.ShareVariantOutline, async () => { var p = EnsureFile(); if (p != null) await CaptureService.ShareAsync(this, new[] { p }, null, Path.GetFileName(p)); }),
            B("Show in folder", "Show in folder", MaterialIconKind.FolderOutline, () => { if (EnsureFile() is { } p) AppHost.Platform.ShowInFolder(p); }),
            B("Delete", "Delete", MaterialIconKind.DeleteOutline, Delete));
        var root = new DockPanel { Margin = new Thickness(12) };
        var top = U.Col(6, bar, _info);
        DockPanel.SetDock(top, Avalonia.Controls.Dock.Bottom);
        top.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(top);
        root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x20, 0x80, 0x80, 0x80)), CornerRadius = new CornerRadius(6), Child = img });
        Content = root;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); else if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control)) Save(); };
        Refresh();
    }

    void Refresh()
    {
        _save.IsEnabled = FilePath == null;
        _info.Text = $"{_bmp.Width} × {_bmp.Height} px" + (FilePath != null ? $" • {FilePath} • {StorageUsage.Size(new FileInfo(FilePath).Length)}" : " • not saved yet");
    }

    string? EnsureFile() { if (FilePath == null) Save(); return FilePath; }

    public void Save()
    {
        if (FilePath != null) return;
        try { FilePath = Screenshots.Save(_bmp, SO.FolderOrDefault, SO, DateTime.Now); Toast.Show("Saved " + Path.GetFileName(FilePath)); ScreenshotSill.LastPanel?.RenderGallery(); }
        catch (Exception ex) { Toast.Show("Couldn't save: " + ex.Message, error: true); }
        Refresh();
    }

    async Task SaveAs()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = Path.GetFileName(Screenshots.NewPath(StorageUsage.TempDir, SO.Format, DateTime.Now)),
            FileTypeChoices = new[]
            {
                new FilePickerFileType("PNG") { Patterns = new[] { "*.png" } }, new FilePickerFileType("JPEG") { Patterns = new[] { "*.jpg" } },
                new FilePickerFileType("WEBP") { Patterns = new[] { "*.webp" } }, new FilePickerFileType("BMP") { Patterns = new[] { "*.bmp" } },
            },
        });
        if (file?.TryGetLocalPath() is not { } p) return;
        await SaveTo(p);
    }

    public async Task SaveTo(string p)
    {
        var fmt = Path.GetExtension(p).ToLowerInvariant() switch { ".jpg" or ".jpeg" => ImageFormat.Jpeg, ".webp" => ImageFormat.Webp, ".bmp" => ImageFormat.Bmp, _ => ImageFormat.Png };
        await File.WriteAllBytesAsync(p, ImageTools.Encode(_bmp, fmt, SO.Quality));
        FilePath = p;
        Toast.Show("Saved " + Path.GetFileName(p));
        Refresh();
    }

    void Edit()
    {
        var p = EnsureFile();
        if (p == null) return;
        ImageEditorWindow.Open(p);
        Close();
    }

    public void Delete()
    {
        if (FilePath != null)
        {
            try { AppHost.Platform.Recycle(FilePath); Toast.Show("Moved to the Recycle Bin"); }
            catch (Exception ex) { Toast.Show("Couldn't delete: " + ex.Message, error: true); return; }
            ScreenshotSill.LastPanel?.RenderGallery();
        }
        Close();
    }

    protected override void OnClosed(EventArgs e) { base.OnClosed(e); _bmp.Dispose(); }
}

/// <summary>Text read from a picture: edit, copy, share, save, read again in another language.</summary>
public sealed class ScreenTextWindow : Window
{
    public static ScreenTextWindow? Last { get; private set; }
    OcrEntry _entry;
    readonly TextBox _text;
    readonly ComboBox _lang;
    readonly TextBlock _info = U.Caption("");
    readonly Image _thumb = new() { MaxHeight = 120, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
    readonly List<OcrLanguage> _langs;
    public string Text => _text.Text ?? "";
    public OcrEntry Entry => _entry;

    public static ScreenTextWindow Show(OcrEntry e, OcrOutcome? r = null)
    {
        if (Last != null) { Last.Load(e, r); Last.Activate(); return Last; }
        var w = new ScreenTextWindow(e, r);
        Last = w;
        w.Closed += (_, _) => { if (Last == w) Last = null; };
        w.Show();
        w.Activate();
        return w;
    }

    ScreenTextWindow(OcrEntry e, OcrOutcome? r)
    {
        _entry = e;
        Title = "Screen text - Ledge";
        Icon = App.Bar?.Icon;
        Width = 640; Height = 560; MinWidth = 420; MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _text = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 14 };
        AutomationProperties.SetName(_text, "Extracted text");
        _langs = CaptureService.Languages().ToList();
        _lang = U.Combo(new[] { "Automatic" }.Concat(_langs.Select(l => l.Name)));
        AutomationProperties.SetName(_lang, "Language");
        Button B(string text, string name, MaterialIconKind icon, Func<Task> a, bool accent = false) { var b = U.BtnAsync(text, a, icon, accent); AutomationProperties.SetName(b, name); return b; }
        var buttons = U.Wrap(
            B("Copy", "Copy text", MaterialIconKind.ContentCopy, async () => { var t = SelectedOrAll(); await AppHost.Platform.SetClipboardTextAsync(t, addToHistory: true); Toast.Show(_text.SelectedText is { Length: > 0 } ? "Selection copied" : "Text copied"); }, accent: true),
            B("Extract again", "Extract again", MaterialIconKind.Refresh, ExtractAgain),
            B("Share", "Share text", MaterialIconKind.ShareVariantOutline, () => CaptureService.ShareAsync(this, Array.Empty<string>(), Text, "Text from Ledge")),
            B("Save as .txt", "Save text", MaterialIconKind.ContentSaveOutline, SaveText),
            B("New area", "New area", MaterialIconKind.SelectDrag, async () => { Hide(); await Task.Delay(150); var en = await CaptureService.ExtractFromScreenAsync(CaptureKind.Area); if (en == null && IsVisible == false) Show(); }));
        var langRow = U.Row(8, new TextBlock { Text = "Language", VerticalAlignment = VerticalAlignment.Center }, _lang);
        var top = U.Col(8, _thumb, langRow, _info);
        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(top, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        buttons.Margin = new Thickness(0, 10, 0, 0);
        _text.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(top); root.Children.Add(buttons); root.Children.Add(_text);
        Content = root;
        KeyDown += (_, ev) => { if (ev.Key == Key.Escape) Close(); };
        // edits are kept in the history entry
        _text.LostFocus += (_, _) => Commit();
        Closing += (_, _) => Commit();
        Load(e, r);
    }

    bool _loaded;

    /// <summary>Keeps your edits in the history entry (not before the first text is shown, or the entry would be emptied).</summary>
    void Commit()
    {
        if (!_loaded || _entry.Text == Text) return;
        _entry.Text = Text;
        if (CaptureService.History.Items.Contains(_entry)) CaptureService.History.Save();
    }

    string SelectedOrAll() => _text.SelectedText is { Length: > 0 } s ? s : Text;

    public void Load(OcrEntry e, OcrOutcome? r)
    {
        Commit();
        _entry = e;
        _text.Text = e.Text;
        _loaded = true;
        var idx = _langs.FindIndex(l => l.Tag == e.Language);
        _lang.SelectedIndex = string.IsNullOrEmpty(AppHost.Settings.Ocr.Language) ? 0 : Math.Max(0, _langs.FindIndex(l => l.Tag == AppHost.Settings.Ocr.Language) + 1);
        _thumb.Source = e.ImagePath != null && File.Exists(e.ImagePath) ? new Bitmap(e.ImagePath) : null;
        _thumb.IsVisible = _thumb.Source != null;
        var lines = e.Text.Split('\n').Count(l => l.Trim().Length > 0);
        _info.Text = $"{e.Source} • {e.Time:g} • {(idx >= 0 ? _langs[idx].Name : e.Language)}" + (r != null ? $" • {r.Engine}" : "") + $" • {lines} lines, {e.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length} words";
    }

    public async Task ExtractAgain()
    {
        if (_entry.ImagePath == null || !File.Exists(_entry.ImagePath)) { Toast.Show("The picture for this text is no longer kept.", error: true); return; }
        var lang = _lang.SelectedIndex > 0 ? _langs[_lang.SelectedIndex - 1].Tag : "";
        using var bmp = ImageTools.Load(_entry.ImagePath);
        var r = await CaptureService.ReadTextAsync(bmp, lang);
        if (r.Error != null) { Toast.Show(r.Error, error: true, seconds: 8); return; }
        _entry.Text = r.Text; _entry.Language = r.Language;
        if (CaptureService.History.Items.Contains(_entry)) CaptureService.History.Save();
        Load(_entry, r);
        Toast.Show($"Read again in {CaptureService.LanguageName(r.Language)}");
    }

    public void SelectLanguage(int index) => _lang.SelectedIndex = index;

    async Task SaveText()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = $"Text {_entry.Time:yyyy-MM-dd HHmmss}.txt",
            FileTypeChoices = new[] { new FilePickerFileType("Text") { Patterns = new[] { "*.txt" } } },
        });
        if (file?.TryGetLocalPath() is not { } p) return;
        await File.WriteAllTextAsync(p, Text);
        Toast.Show("Saved " + Path.GetFileName(p));
    }
}
