using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui.Images;

/// <summary>
/// Detailed preview of one picture: the image itself (original or result), its file size and dimensions, the Image
/// tool's current settings, the expected output (worked out in memory with exactly those settings), and the final
/// result's size when it has been processed. Arrow keys step through the list.
/// </summary>
public sealed class ImagePreviewWindow : Window
{
    static ImagePreviewWindow? _open;
    ImageItem _item;
    readonly Image _image = new() { Stretch = Stretch.Uniform };
    readonly StackPanel _info = new() { Spacing = 6 };
    readonly TextBlock _expected = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap };
    readonly ToggleButton _showResult = new() { Content = "Result" };
    readonly ToggleButton _showOriginal = new() { Content = "Original", IsChecked = true };
    ImageResult? _preview;
    int _version;

    public static ImageItem? ShowingItem => _open?._item;
    public static string ExpectedText => _open?._expected.Text ?? "";
    public static bool IsOpen => _open != null;

    public static void Open(ImageItem item)
    {
        App.Bar?.OpenFlyout?.Hide();
        if (_open == null) { _open = new ImagePreviewWindow(item); _open.Closed += (_, _) => _open = null; _open.Show(); }
        else _open.Load(item);
        _open.Activate();
    }

    public static void CloseIfOpen() => _open?.Close();

    ImagePreviewWindow(ImageItem item)
    {
        _item = item;
        Title = "Image preview - Ledge";
        Width = 1000; Height = 680; MinWidth = 620; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = App.Bar?.Icon;

        _showOriginal.IsCheckedChanged += (_, _) => { if (_showOriginal.IsChecked == true) { _showResult.IsChecked = false; ShowImage(); } else if (_showResult.IsChecked != true) _showOriginal.IsChecked = true; };
        _showResult.IsCheckedChanged += (_, _) => { if (_showResult.IsChecked == true) { _showOriginal.IsChecked = false; ShowImage(); } else if (_showOriginal.IsChecked != true) _showOriginal.IsChecked = true; };

        var nav = U.Row(6,
            U.IconButton(MaterialIconKind.ChevronLeft, "Previous picture (Left arrow)", () => Step(-1)),
            _showOriginal, _showResult,
            U.IconButton(MaterialIconKind.ChevronRight, "Next picture (Right arrow)", () => Step(1)));
        nav.HorizontalAlignment = HorizontalAlignment.Center;
        var checker = new Border { Background = new SolidColorBrush(Color.FromArgb(0x18, 0x80, 0x80, 0x80)), CornerRadius = new CornerRadius(8), Child = _image, Padding = new Thickness(8) };
        var left = new DockPanel();
        DockPanel.SetDock(nav, Avalonia.Controls.Dock.Bottom);
        nav.Margin = new Thickness(0, 8, 0, 0);
        left.Children.Add(nav);
        left.Children.Add(checker);

        var actions = U.Wrap(
            U.Btn("Editing canvas", () => ImageEditorWindow.Open(_item.Path), MaterialIconKind.ImageEditOutline),
            U.Btn("Copy original", () => _ = ImageQueue.CopyFileImageAsync(_item.Path, "Original"), MaterialIconKind.ContentCopy),
            U.Btn("Copy result", () => { if (_item.Result is { } r) _ = ImageQueue.CopyImageAsync(ImageJobs.ToPng(r), "Result"); else if (_preview is { } p) _ = ImageQueue.CopyImageAsync(ImageJobs.ToPng(p), "Preview result"); }, MaterialIconKind.ContentCopy),
            U.BtnAsync("Save result", async () =>
            {
                var r = _item.Result ?? _preview ?? throw new InvalidOperationException("No result yet.");
                var o = await Task.Run(() => ImageJobs.Save(_item.Path, r));
                _item.Result = r; _item.ResultPath = o;
                ImageQueue.Raise();
                Load(_item);
                Toast.Show("Saved " + System.IO.Path.GetFileName(o));
            }, MaterialIconKind.ContentSaveOutline));
        foreach (var c in actions.Children) c.Margin = new Thickness(0, 0, 6, 6);
        var right = new ScrollViewer { Content = U.Col(10, _info, actions), Width = 330, Padding = new Thickness(12, 0, 4, 0) };
        var root = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(right, Avalonia.Controls.Dock.Right);
        root.Children.Add(right);
        root.Children.Add(left);
        Content = root;
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Left) Step(-1);
            else if (e.Key == Avalonia.Input.Key.Right) Step(1);
            else if (e.Key == Avalonia.Input.Key.Escape) Close();
        };
        Load(item);
    }

    void Step(int d)
    {
        var list = ImageQueue.Items;
        if (list.Count == 0) return;
        var i = list.IndexOf(_item);
        Load(list[((i < 0 ? 0 : i) + d + list.Count) % list.Count]);
    }

    static Control Row(string label, string value) => U.Row(8, new TextBlock { Text = label, Width = 120, Opacity = 0.7, FontSize = 13 }, new TextBlock { Text = value, FontSize = 13, TextWrapping = TextWrapping.Wrap, MaxWidth = 190 });
    static Control Head(string t) => new TextBlock { Text = t, FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) };

    void Load(ImageItem item)
    {
        _item = item;
        item.Refresh();
        _preview = null;
        var v = ++_version;
        Title = item.Name + " - Ledge";
        var job = ImageQueue.CurrentJob;
        _info.Children.Clear();
        _info.Children.Add(Head("Original"));
        _info.Children.Add(Row("File", item.Name));
        _info.Children.Add(Row("Format", System.IO.Path.GetExtension(item.Path).TrimStart('.').ToUpperInvariant()));
        _info.Children.Add(Row("File size", Bytes.Format(item.Bytes)));
        _info.Children.Add(Row("Dimensions", $"{item.Width} × {item.Height} px"));
        _info.Children.Add(Row("Folder", System.IO.Path.GetDirectoryName(item.Path) ?? ""));
        _info.Children.Add(Head("Current settings"));
        _info.Children.Add(U.Text(job.Describe()));
        _info.Children.Add(Head("Expected output"));
        _expected.Text = "Working it out…";
        _info.Children.Add(_expected);
        if (item.Result is { } r)
        {
            _info.Children.Add(Head("Final result"));
            _info.Children.Add(Row("File", System.IO.Path.GetFileName(item.ResultPath ?? "")));
            _info.Children.Add(Row("File size", Bytes.Format(r.Data.Length) + Saving(item.Bytes, r.Data.Length)));
            _info.Children.Add(Row("Dimensions", $"{r.Width} × {r.Height} px"));
            _info.Children.Add(Row("Format", r.Format.ToString().ToUpperInvariant()));
            if (!string.IsNullOrEmpty(r.Note)) _info.Children.Add(U.Caption(r.Note));
        }
        _showResult.IsEnabled = item.Result != null;
        if (item.Result == null) { _showResult.IsChecked = false; _showOriginal.IsChecked = true; }
        ShowImage();
        _ = Task.Run(() =>
        {
            try { return (ImageJobs.Run(item.Path, job), (string?)null); }
            catch (Exception ex) { return ((ImageResult?)null, ex.Message); }
        }).ContinueWith(t => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (v != _version) return;
            var (res, err) = t.Result;
            _preview = res;
            _expected.Text = res == null ? "Can't work it out: " + err
                : $"{res.Width} × {res.Height} px, {res.Format.ToString().ToUpperInvariant()}, {Bytes.Format(res.Data.Length)}{Saving(item.Bytes, res.Data.Length)}" + (string.IsNullOrEmpty(res.Note) ? "" : $"\n{res.Note}");
            if (item.Result == null && res != null) { _showResult.IsEnabled = true; _showResult.Content = "Expected result"; }
            else _showResult.Content = "Result";
        }));
    }

    static string Saving(long before, long after) =>
        before <= 0 ? "" : after < before ? $" ({100.0 * (before - after) / before:0}% smaller)" : after > before ? $" ({100.0 * (after - before) / before:0}% bigger)" : " (same)";

    void ShowImage()
    {
        Bitmap? bmp = null;
        if (_showResult.IsChecked == true)
        {
            var data = _item.Result?.Data ?? _preview?.Data;
            if (data != null) { try { bmp = U.Image(ImageJobs.ToPng(_item.Result ?? _preview!)); } catch { } }
        }
        bmp ??= U.Image(ImageItem.ThumbPng(_item.Path, 1600));
        _image.Source = bmp;
    }
}
