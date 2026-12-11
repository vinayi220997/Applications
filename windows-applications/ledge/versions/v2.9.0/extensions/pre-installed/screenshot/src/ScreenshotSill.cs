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

// =========================================================================== Screenshot
public sealed class ScreenshotSill : Sill
{
    public override string Id => "screenshot";
    public override string Title => "Screenshot";
    public override MaterialIconKind Icon => MaterialIconKind.MonitorScreenshot;
    public override string Description => "Capture an area or the whole screen; preview, save, copy, share and browse your screenshots";
    public override bool OpensWindows => true;

    public static ScreenshotPanel? LastPanel { get; private set; }
    static ScreenshotSill() => ToolHooks.ScreenshotsChanged += () => LastPanel?.RenderGallery();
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
