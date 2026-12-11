using Ledge.App;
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
                var f = await ToolHooks.PickFiles(CaptureService.ImageTypes, multiple: false);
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
