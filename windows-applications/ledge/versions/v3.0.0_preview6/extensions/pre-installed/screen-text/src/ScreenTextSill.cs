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

        /// <summary>The last way of reading used (highlighted; the main button repeats it).</summary>
        static int _lastMode;

        public ScreenTextPanel()
        {
            Spacing = Look.Gap;
            // UI1: what to read from, as icon tiles; one click reads, and the main button repeats the last one
            var modes = new (MaterialIconKind Icon, string Title, string Sub, string Name, Func<Task> Run)[]
            {
                (MaterialIconKind.SelectDrag, "Area", "Drag a box", "Read area", () => CaptureService.ExtractFromScreenAsync(CaptureKind.Area)),
                (MaterialIconKind.WindowMaximize, "Window", "Click a window", "Read window", () => CaptureService.ExtractFromScreenAsync(CaptureKind.Window)),
                (MaterialIconKind.Monitor, "Full screen", "This screen", "Read full screen", () => CaptureService.ExtractFromScreenAsync(CaptureKind.FullScreen)),
                (MaterialIconKind.Gesture, "Free draw", "Any shape", "Read free-hand area", () => CaptureService.ExtractFromScreenAsync(CaptureKind.FreeDraw)),
                (MaterialIconKind.VectorPolygon, "Tilted text", "4 corners", "Read tilted text", () => CaptureService.ExtractFromScreenAsync(CaptureKind.Polygon)),
                (MaterialIconKind.SelectionMultiple, "Several areas", "Shift adds", "Read several areas", () => CaptureService.ExtractFromScreenAsync(CaptureKind.Multiple)),
                (MaterialIconKind.ContentPaste, "Clipboard", "Copied picture", "Read clipboard picture", async () => { await CaptureService.ExtractFromClipboardAsync(); }),
                (MaterialIconKind.ImageOutline, "Image file", "Open or drop", "Read picture file", async () =>
                {
                    var f = await ToolHooks.PickFiles(CaptureService.ImageTypes, multiple: false);
                    if (f.Count > 0) await CaptureService.ExtractFromFileAsync(f[0]);
                }),
            };
            Button? main = null;
            TileSet? tiles = null;
            async Task Run(int i)
            {
                _lastMode = i;
                tiles?.Select(i);
                if (main != null) { main.Content = MainContent(); main.IsEnabled = false; }
                try { await modes[i].Run(); }
                catch (Exception ex) { Toast.Show(ex.Message, error: true); Log.Error("screen text " + modes[i].Name, ex); }
                finally { if (main != null) main.IsEnabled = true; }
            }
            Control MainContent() => U.Row(8, U.Icon(MaterialIconKind.TextRecognition, 16), new TextBlock { Text = "Read " + modes[_lastMode].Title.ToLowerInvariant() + " again", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold });
            tiles = Kit.Tiles(modes.Select(m => (m.Icon, m.Title, m.Sub)), _lastMode, i => _ = Run(i), columns: 4);
            for (var i = 0; i < modes.Length; i++)
            {
                AutomationProperties.SetName(tiles.Buttons[i], modes[i].Name);
                tiles.Buttons[i].MinHeight = 76;
            }
            ToolTip.SetTip(tiles.Buttons[4], "Click the four corners of text at an angle, starting at its top-left and going along it; it's straightened before reading.");
            Children.Add(Kit.Section("Read text from", tiles));
            main = Kit.Primary("", () => _ = Run(_lastMode));
            main.Content = MainContent();
            AutomationProperties.SetName(main, "Read again");
            Children.Add(main);

            _langs = CaptureService.Languages().ToList();
            _lang = U.Combo(new[] { O.AutoDetect ? "Automatic" : "Your language" }.Concat(_langs.Select(l => l.Name)));
            _lang.SelectedIndex = Math.Max(0, _langs.FindIndex(l => l.Tag == O.Language) + 1);
            _lang.MinWidth = 130;
            AutomationProperties.SetName(_lang, "OCR language");
            _lang.SelectionChanged += (_, _) => U.Safe(() => { O.Language = _lang.SelectedIndex > 0 ? _langs[_lang.SelectedIndex - 1].Tag : ""; AppHost.Settings.Save(); });
            var langHint = _langs.Count == 0
                ? (OperatingSystem.IsWindows() ? "No OCR language is installed in Windows. Add one in Windows Settings › Time & language › Language & region (with its optical character recognition feature)." : "No OCR engine is installed.")
                : $"{_langs.Count} installed · {(O.AutoDetect ? "detected automatically" : "your Windows language")}";
            Children.Add(Kit.Row(MaterialIconKind.Translate, "Language", langHint, _lang));
            Children.Add(Kit.Secondary("Tip: drop a picture on this tool to read it."));
            var clear = U.IconButton(MaterialIconKind.DeleteSweepOutline, "Clear screen text history", () => { CaptureService.History.Clear(); Toast.Show("Screen text history cleared"); }, 15);
            var head = new DockPanel { Children = { clear.Also(c => DockPanel.SetDock(c, Avalonia.Controls.Dock.Right)), Kit.Label("Recent").Also(l => l.VerticalAlignment = VerticalAlignment.Center) } };
            Children.Add(head);
            Children.Add(_history);
            RenderHistory();
            U.WhileAttached(this, () => CaptureService.History.Changed += OnChanged, () => CaptureService.History.Changed -= OnChanged);
        }

        void OnChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(RenderHistory);

        public void RenderHistory()
        {
            _history.Children.Clear();
            var items = CaptureService.History.Items.AsEnumerable().Reverse().Take(6).ToList();
            if (items.Count == 0)
            {
                _history.Children.Add(Kit.Empty(MaterialIconKind.TextRecognition, O.KeepHistory ? "No text read yet" : "History is off",
                    O.KeepHistory ? "Text you read appears here, ready to copy again." : "Turn it on in Settings › Screen text."));
                return;
            }
            foreach (var e in items)
            {
                var first = e.Text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "(no text)";
                var b = new Button
                {
                    Classes = { "row" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 6),
                    Content = U.Col(1, new TextBlock { Text = first.Length > 60 ? first[..60] + "…" : first, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = Ty.Body }, U.Caption($"{e.Time:ddd HH:mm} · {e.Source} · {CaptureService.LanguageName(e.Language)}")),
                };
                AutomationProperties.SetName(b, "Screen text " + e.Time.ToString("O"));
                var entry = e;
                b.Click += (_, _) => U.Safe(() => { App.Bar?.OpenFlyout?.Hide(); ScreenTextWindow.Show(entry); });
                var copy = U.IconButton(MaterialIconKind.ContentCopy, "Copy", () => _ = AppHost.Platform.SetClipboardTextAsync(entry.Text, addToHistory: true).ContinueWith(_ => Toast.Show("Text copied")), 14);
                var del = U.IconButton(MaterialIconKind.Close, "Remove", () => CaptureService.History.Remove(entry), 14);
                var actions = U.Row(0, copy, del);
                actions.VerticalAlignment = VerticalAlignment.Center;
                var row = new DockPanel();
                DockPanel.SetDock(actions, Avalonia.Controls.Dock.Right);
                row.Children.Add(actions); row.Children.Add(b);
                var card = U.Card(row).Also(c => c.Padding = new Thickness(2));
                Motion.RevealOnHover(card, actions);
                _history.Children.Add(card);
            }
        }
    }
}
