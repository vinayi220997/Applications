using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Screenshot
public sealed class ScreenshotSill : Sill
{
    public override string Id => "screenshot";
    public override string Title => "Screenshot";
    public override MaterialIconKind Icon => MaterialIconKind.MonitorScreenshot;
    public override string Description => "Capture an area or the whole screen; preview, save, copy, share and browse your screenshots";
    public override bool OpensWindows => true;

    public static ScreenshotPanel? LastPanel { get; private set; }
    public override Control CreatePanel() => LastPanel = new ScreenshotPanel();

    public sealed class ScreenshotPanel : StackPanel
    {
        static ScreenshotOptions O => AppHost.Settings.Screenshot;
        readonly WrapPanel _gallery = new() { Orientation = Orientation.Horizontal };
        readonly TextBlock _count = U.Caption("");
        readonly ComboBox _delay = U.Combo(new[] { "No delay", "3 seconds", "5 seconds", "10 seconds" });
        int _shown = 9;

        public ScreenshotPanel()
        {
            Spacing = 8;
            Button Big(string text, string name, MaterialIconKind icon, CaptureKind kind)
            {
                var b = U.BtnAsync(text, () => CaptureService.TakeScreenshotAsync(kind), icon, accent: kind == CaptureKind.Area);
                AutomationProperties.SetName(b, name);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                return b;
            }
            var grid = new UniformGrid { Columns = 2 };
            grid.Children.Add(Big("Area", "Capture area", MaterialIconKind.SelectDrag, CaptureKind.Area).Also(b => b.Margin = new Thickness(0, 0, 4, 0)));
            grid.Children.Add(Big("Full screen", "Capture full screen", MaterialIconKind.Monitor, CaptureKind.FullScreen).Also(b => b.Margin = new Thickness(4, 0, 0, 0)));
            grid.Children.Add(Big("Window", "Capture window", MaterialIconKind.WindowMaximize, CaptureKind.Window).Also(b => b.Margin = new Thickness(0, 4, 4, 0)));
            grid.Children.Add(Big("Screen", "Capture one screen", MaterialIconKind.MonitorScreenshot, CaptureKind.Monitor).Also(b => b.Margin = new Thickness(4, 4, 0, 0)));
            grid.Children.Add(Big("Free draw", "Capture free-hand area", MaterialIconKind.Gesture, CaptureKind.FreeDraw).Also(b => b.Margin = new Thickness(0, 4, 4, 0)));
            grid.Children.Add(Big("Several areas", "Capture several areas", MaterialIconKind.SelectionMultiple, CaptureKind.Multiple).Also(b => b.Margin = new Thickness(4, 4, 0, 0)));
            Children.Add(grid);
            Children.Add(U.Caption("In the selection you can switch tools (rectangle, ellipse, polygon, free draw, window, screen); Shift adds, Alt subtracts. Press Enter or Capture when done."));
            _delay.SelectedIndex = O.DelaySeconds switch { 3 => 1, 5 => 2, 10 => 3, _ => 0 };
            AutomationProperties.SetName(_delay, "Delay");
            _delay.SelectionChanged += (_, _) => U.Safe(() => { O.DelaySeconds = _delay.SelectedIndex switch { 1 => 3, 2 => 5, 3 => 10, _ => 0 }; AppHost.Settings.Save(); });
            Children.Add(U.Row(8, new TextBlock { Text = "Delay", VerticalAlignment = VerticalAlignment.Center }, _delay));
            Children.Add(U.Caption($"Saved as {O.Format.ToString().ToUpperInvariant()} in {O.FolderOrDefault}" + (O.CopyToClipboard ? ", and copied" : "")));
            Children.Add(U.Separator());
            Children.Add(U.Row(8, new TextBlock { Text = "Gallery", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }, _count));
            Children.Add(_gallery);
            var folder = U.Btn("Open folder", () => { System.IO.Directory.CreateDirectory(O.FolderOrDefault); AppHost.Platform.Open(O.FolderOrDefault); }, MaterialIconKind.FolderOpenOutline);
            var settings = U.Btn("Settings", () => SettingsWindow.ShowPage("screenshot"), MaterialIconKind.CogOutline);
            Children.Add(U.Row(6, folder, settings));
            RenderGallery();
        }

        public void RenderGallery()
        {
            _gallery.Children.Clear();
            var files = Screenshots.List(O.FolderOrDefault);
            _count.Text = files.Count == 0 ? "" : $"{files.Count} pictures, {StorageUsage.Size(files.Sum(f => f.Bytes))}";
            if (files.Count == 0) { _gallery.Children.Add(U.Caption("Your screenshots appear here.")); return; }
            foreach (var f in files.Take(_shown))
            {
                Bitmap? thumb = null;
                try { using var s = System.IO.File.OpenRead(f.Path); thumb = Bitmap.DecodeToWidth(s, 220); } catch { }
                var b = new Button
                {
                    Width = 110, Height = 72, Padding = new Thickness(2), Margin = new Thickness(0, 0, 6, 6),
                    Content = thumb != null ? new Image { Source = thumb, Stretch = Stretch.UniformToFill } : new TextBlock { Text = System.IO.Path.GetFileName(f.Path), FontSize = 10, TextWrapping = TextWrapping.Wrap },
                };
                ToolTip.SetTip(b, $"{System.IO.Path.GetFileName(f.Path)}\n{f.Time:g} • {StorageUsage.Size(f.Bytes)}");
                AutomationProperties.SetName(b, "Screenshot " + System.IO.Path.GetFileName(f.Path));
                var path = f.Path;
                b.Click += (_, _) => U.Safe(() => { App.Bar?.OpenFlyout?.Hide(); CapturePreviewWindow.ShowFile(path); });
                b.ContextMenu = new ContextMenu
                {
                    Items =
                    {
                        Item("Open", () => { App.Bar?.OpenFlyout?.Hide(); CapturePreviewWindow.ShowFile(path); }),
                        Item("Copy", () => _ = AppHost.Platform.SetClipboardImageAsync(System.IO.File.ReadAllBytes(path) is var bytes && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? bytes : ImageTools.Encode(ImageTools.Load(path), ImageFormat.Png, 100), addToHistory: true)),
                        Item("Extract text", () => _ = CaptureService.ExtractFromFileAsync(path)),
                        Item("Share", () => { if (TopLevel.GetTopLevel(this) is { } tl) _ = CaptureService.ShareAsync(tl, new[] { path }, null, System.IO.Path.GetFileName(path)); }),
                        Item("Show in folder", () => AppHost.Platform.ShowInFolder(path)),
                        Item("Delete", () => { AppHost.Platform.Recycle(path); Toast.Show("Moved to the Recycle Bin"); RenderGallery(); }),
                    },
                };
                _gallery.Children.Add(b);
            }
            if (files.Count > _shown)
                _gallery.Children.Add(U.Btn($"Show more ({files.Count - _shown})", () => { _shown += 12; RenderGallery(); }).Also(b => AutomationProperties.SetName(b, "Show more screenshots")));
        }

        static MenuItem Item(string text, Action a) { var m = new MenuItem { Header = text }; m.Click += (_, _) => U.Safe(a); return m; }
    }
}

// =========================================================================== Screen text (OCR)
public sealed class ScreenTextSill : Sill
{
    public override string Id => "ocr";
    public override string Title => "Screen text";
    public override MaterialIconKind Icon => MaterialIconKind.TextRecognition;
    public override string Description => "Copy text from anything on screen, or from a picture, with Windows' own OCR";
    public override bool OpensWindows => true;

    public override bool AcceptDrop(IReadOnlyList<string> files)
    {
        var pic = files.FirstOrDefault(f => new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" }.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()));
        if (pic == null) return false;
        _ = CaptureService.ExtractFromFileAsync(pic);
        return true;
    }

    public static ScreenTextPanel? LastPanel { get; private set; }
    public override Control CreatePanel() => LastPanel = new ScreenTextPanel();

    public sealed class ScreenTextPanel : StackPanel
    {
        static OcrOptions O => AppHost.Settings.Ocr;
        readonly StackPanel _history = new() { Spacing = 4 };
        readonly ComboBox _lang;
        readonly List<OcrLanguage> _langs;

        public ScreenTextPanel()
        {
            Spacing = 8;
            Button B(string text, string name, MaterialIconKind icon, Func<Task> a, bool accent = false)
            {
                var b = U.BtnAsync(text, a, icon, accent);
                AutomationProperties.SetName(b, name);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                b.Margin = new Thickness(0, 0, 4, 4);
                return b;
            }
            var grid = new UniformGrid { Columns = 2 };
            grid.Children.Add(B("Select area", "Read area", MaterialIconKind.SelectDrag, () => CaptureService.ExtractFromScreenAsync(CaptureKind.Area), accent: true));
            grid.Children.Add(B("Full screen", "Read full screen", MaterialIconKind.Monitor, () => CaptureService.ExtractFromScreenAsync(CaptureKind.FullScreen)));
            grid.Children.Add(B("Window", "Read window", MaterialIconKind.WindowMaximize, () => CaptureService.ExtractFromScreenAsync(CaptureKind.Window)));
            grid.Children.Add(B("Free draw", "Read free-hand area", MaterialIconKind.Gesture, () => CaptureService.ExtractFromScreenAsync(CaptureKind.FreeDraw)));
            grid.Children.Add(B("Tilted text (4 points)", "Read tilted text", MaterialIconKind.VectorPolygon, () => CaptureService.ExtractFromScreenAsync(CaptureKind.Polygon)).Also(b => ToolTip.SetTip(b, "Click the four corners of text at an angle, starting at its top-left and going along it; it's straightened before reading.")));
            grid.Children.Add(B("Several areas", "Read several areas", MaterialIconKind.SelectionMultiple, () => CaptureService.ExtractFromScreenAsync(CaptureKind.Multiple)));
            grid.Children.Add(B("Picture file…", "Read picture file", MaterialIconKind.ImageOutline, async () =>
            {
                var f = await LauncherSill.PickFiles(CaptureService.ImageTypes, multiple: false);
                if (f.Count > 0) await CaptureService.ExtractFromFileAsync(f[0]);
            }));
            grid.Children.Add(B("Clipboard picture", "Read clipboard picture", MaterialIconKind.ContentPaste, async () => { await CaptureService.ExtractFromClipboardAsync(); }));
            Children.Add(grid);

            _langs = CaptureService.Languages().ToList();
            _lang = U.Combo(new[] { O.AutoDetect ? "Automatic (detect)" : "Automatic (your language)" }.Concat(_langs.Select(l => l.Name)));
            _lang.SelectedIndex = Math.Max(0, _langs.FindIndex(l => l.Tag == O.Language) + 1);
            AutomationProperties.SetName(_lang, "OCR language");
            _lang.SelectionChanged += (_, _) => U.Safe(() => { O.Language = _lang.SelectedIndex > 0 ? _langs[_lang.SelectedIndex - 1].Tag : ""; AppHost.Settings.Save(); });
            Children.Add(U.Row(8, new TextBlock { Text = "Language", VerticalAlignment = VerticalAlignment.Center }, _lang));
            if (_langs.Count == 0)
                Children.Add(U.Caption(OperatingSystem.IsWindows() ? "No OCR language is installed in Windows. Add one in Windows Settings › Time & language › Language & region (with its optical character recognition feature)." : "No OCR engine is installed."));
            else Children.Add(U.Caption($"{_langs.Count} languages installed • You can also drop a picture on this tool."));
            Children.Add(U.Separator());
            Children.Add(new TextBlock { Text = "Recent", FontWeight = FontWeight.SemiBold });
            Children.Add(_history);
            var clear = U.Btn("Clear history", () => { CaptureService.History.Clear(); Toast.Show("Screen text history cleared"); }, MaterialIconKind.DeleteSweepOutline);
            AutomationProperties.SetName(clear, "Clear screen text history");
            Children.Add(U.Row(6, clear, U.Btn("Settings", () => SettingsWindow.ShowPage("ocr"), MaterialIconKind.CogOutline)));
            RenderHistory();
            U.WhileAttached(this, () => CaptureService.History.Changed += OnChanged, () => CaptureService.History.Changed -= OnChanged);
        }

        void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(RenderHistory);

        public void RenderHistory()
        {
            _history.Children.Clear();
            var items = CaptureService.History.Items.AsEnumerable().Reverse().Take(6).ToList();
            if (items.Count == 0) { _history.Children.Add(U.Caption(O.KeepHistory ? "Text you extract appears here." : "History is turned off in Settings.")); return; }
            foreach (var e in items)
            {
                var first = e.Text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "(no text)";
                var b = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 4),
                    Content = U.Col(1, new TextBlock { Text = first.Length > 60 ? first[..60] + "…" : first, TextTrimming = TextTrimming.CharacterEllipsis }, U.Caption($"{e.Time:ddd HH:mm} • {e.Source} • {CaptureService.LanguageName(e.Language)}")),
                };
                AutomationProperties.SetName(b, "Screen text " + e.Time.ToString("O"));
                var entry = e;
                b.Click += (_, _) => U.Safe(() => { App.Bar?.OpenFlyout?.Hide(); ScreenTextWindow.Show(entry); });
                var copy = U.IconButton(MaterialIconKind.ContentCopy, "Copy", () => _ = AppHost.Platform.SetClipboardTextAsync(entry.Text, addToHistory: true).ContinueWith(_ => Toast.Show("Text copied")), 14);
                var del = U.IconButton(MaterialIconKind.Close, "Remove", () => CaptureService.History.Remove(entry), 14);
                var row = new DockPanel();
                DockPanel.SetDock(del, Avalonia.Controls.Dock.Right); DockPanel.SetDock(copy, Avalonia.Controls.Dock.Right);
                row.Children.Add(del); row.Children.Add(copy); row.Children.Add(b);
                _history.Children.Add(row);
            }
        }
    }
}
