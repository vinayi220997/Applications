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

        static int _lastMode;

        public ScreenshotPanel()
        {
            Spacing = Look.Gap;
            // UI1: capture modes as icon tiles (one click captures); the main button repeats the last mode
            var modes = new (MaterialIconKind Icon, string Title, string Sub, string Name, CaptureKind Kind)[]
            {
                (MaterialIconKind.SelectDrag, "Area", "Drag a box", "Capture area", CaptureKind.Area),
                (MaterialIconKind.WindowMaximize, "Window", "Click a window", "Capture window", CaptureKind.Window),
                (MaterialIconKind.Monitor, "Full screen", "All screens", "Capture full screen", CaptureKind.FullScreen),
                (MaterialIconKind.MonitorScreenshot, "Screen", "Pick one", "Capture one screen", CaptureKind.Monitor),
                (MaterialIconKind.Gesture, "Free draw", "Any shape", "Capture free-hand area", CaptureKind.FreeDraw),
                (MaterialIconKind.SelectionMultiple, "Several", "Shift adds", "Capture several areas", CaptureKind.Multiple),
            };
            Button? main = null;
            TileSet? tiles = null;
            async Task Run(int i)
            {
                _lastMode = i;
                tiles?.Select(i);
                if (main != null) { main.Content = MainContent(); main.IsEnabled = false; }
                try { await CaptureService.TakeScreenshotAsync(modes[i].Kind); }
                catch (Exception ex) { Toast.Show(ex.Message, error: true); Log.Error("screenshot " + modes[i].Name, ex); }
                finally { if (main != null) main.IsEnabled = true; }
            }
            Control MainContent() => U.Row(8, U.Icon(MaterialIconKind.Camera, 16), new TextBlock { Text = "Capture " + modes[_lastMode].Title.ToLowerInvariant() + " again", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold });
            tiles = Kit.Tiles(modes.Select(m => (m.Icon, m.Title, m.Sub)), _lastMode, i => _ = Run(i), columns: 3);
            for (var i = 0; i < modes.Length; i++) AutomationProperties.SetName(tiles.Buttons[i], modes[i].Name);
            Children.Add(Kit.Section("Capture", tiles));
            main = Kit.Primary("", () => _ = Run(_lastMode));
            main.Content = MainContent();
            AutomationProperties.SetName(main, "Capture again");
            Children.Add(main);
            Children.Add(Kit.Secondary("While selecting: switch tools at the top, Shift adds, Alt subtracts, Enter captures."));

            // delay as pills, not a dropdown
            var delays = new[] { 0, 3, 5, 10 };
            var delayPills = Kit.Pills(new[] { "Now", "3 s", "5 s", "10 s" }, Math.Max(0, Array.IndexOf(delays, O.DelaySeconds)), i => { O.DelaySeconds = delays[i]; AppHost.Settings.Save(); });
            AutomationProperties.SetName(delayPills, "Delay");
            _delay.SelectedIndex = Math.Max(0, Array.IndexOf(delays, O.DelaySeconds));
            Children.Add(Kit.Row(MaterialIconKind.TimerOutline, "Delay", $"Saved as {O.Format.ToString().ToUpperInvariant()}" + (O.CopyToClipboard ? ", and copied" : ""), delayPills));

            var folder = U.IconButton(MaterialIconKind.FolderOpenOutline, "Open folder", () => { System.IO.Directory.CreateDirectory(O.FolderOrDefault); AppHost.Platform.Open(O.FolderOrDefault); }, 15);
            var head = new DockPanel { Children = { folder.Also(c => DockPanel.SetDock(c, Avalonia.Controls.Dock.Right)), U.Row(8, Kit.Label("Recent"), _count).Also(r => r.VerticalAlignment = VerticalAlignment.Center) } };
            Children.Add(head);
            Children.Add(_gallery);
            RenderGallery();
        }

        public void RenderGallery()
        {
            _gallery.Children.Clear();
            var files = Screenshots.List(O.FolderOrDefault);
            _count.Text = files.Count == 0 ? "" : $"{files.Count} pictures, {StorageUsage.Size(files.Sum(f => f.Bytes))}";
            if (files.Count == 0) { _gallery.Children.Add(Kit.Empty(MaterialIconKind.ImageOutline, "No screenshots yet", "Pick a way to capture above. Your screenshots appear here.")); return; }
            foreach (var f in files.Take(_shown))
            {
                Bitmap? thumb = null;
                try { using var s = System.IO.File.OpenRead(f.Path); thumb = Bitmap.DecodeToWidth(s, 220); } catch { }
                var b = new Button
                {
                    Width = 108, Height = 72, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(Look.RadiusSmall), ClipToBounds = true,
                    Content = thumb != null ? new Border { CornerRadius = new CornerRadius(Look.RadiusSmall), ClipToBounds = true, Child = new Image { Source = thumb, Stretch = Stretch.UniformToFill } } : new TextBlock { Text = System.IO.Path.GetFileName(f.Path), FontSize = Ty.X(10), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) },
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
