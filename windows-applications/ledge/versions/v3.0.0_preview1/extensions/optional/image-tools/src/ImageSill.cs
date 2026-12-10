using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui.Images;

/// <summary>
/// Image tool: a list of pictures with thumbnails (browse many at once, paste from the clipboard or Clipboard history,
/// drop on the bar), Resize / Convert / Compress / PDF, a preview window with before/after sizes, an editing canvas,
/// and Copy / Save as / Show in folder for every result.
/// </summary>
public sealed class ImageSill : Sill
{
    public override bool OpensWindows => true;
    public override string Id => "image";
    public override string Title => "Image tools";
    public override MaterialIconKind Icon => MaterialIconKind.ImageEditOutline;
    public override string Description => "Resize, convert, compress, combine into PDF, preview and edit pictures";

    /// <summary>Kept for callers from older versions: the queue's file paths.</summary>
    public static IReadOnlyList<string> Files => ImageQueue.Items.Select(i => i.Path).ToList();

    public override bool AcceptDrop(IReadOnlyList<string> files)
    {
        var images = files.Where(ImageTools.IsImage).ToList();
        if (images.Count == 0) return false;
        ImageQueue.Add(images);
        return true;
    }

    public static readonly FilePickerFileType ImageTypes = new("Images") { Patterns = ImageTools.InputExtensions.Select(e => "*" + e).ToArray() };

    public override Control CreatePanel()
    {
        var grid = new WrapPanel { Orientation = Orientation.Horizontal };
        var results = U.Col(4);
        var count = U.Caption("");

        // ---------------------------------------------------------------- options
        var byPercent = new RadioButton { Content = "By percentage", IsChecked = true, GroupName = "img-rs" + Guid.NewGuid().ToString("N")[..4] };
        var byPixels = new RadioButton { Content = "By pixels", GroupName = byPercent.GroupName };
        var percent = U.Number(50, 1, 1000);
        var width = U.Number(0, 0, 30000); width.Watermark = "auto";
        var height = U.Number(0, 0, 30000); height.Watermark = "auto";
        var keep = new CheckBox { Content = "Keep aspect ratio", IsChecked = true };
        var format = U.Combo(new[] { "PNG", "JPEG", "WEBP", "BMP" }, "JPEG");
        var quality = U.Number(90, 1, 100);
        var level = U.Combo(new[] { "Lossless (no quality loss)", "Light (quality 90)", "Balanced (quality 80)", "Strong (quality 60)", "Custom quality" }, "Balanced (quality 80)");
        var customQ = U.Number(75, 1, 100);
        var maxSide = U.Number(0, 0, 30000); maxSide.Watermark = "keep";
        var target = U.Number(0, 0, 100000); target.Watermark = "none";
        var allowWebp = new CheckBox { Content = "Allow WEBP if smaller (PNG, BMP)" };
        var pageSize = U.Combo(new[] { "Same as each image", "A4", "Letter" }, "Same as each image");
        var margin = U.Number(0, 0, 144);
        var pdfOrder = U.Combo(new[] { "List order", "By file name" }, "List order");
        var opTabs = new TabControl();

        ImageJob Job() => opTabs.SelectedIndex switch
        {
            0 => new ImageJob { Op = ImageOp.Resize, ByPercent = byPercent.IsChecked == true, Percent = (double)(percent.Value ?? 50), Width = width.Value is > 0 ? (int)width.Value : null, Height = height.Value is > 0 ? (int)height.Value : null, KeepAspect = keep.IsChecked == true },
            1 => new ImageJob { Op = ImageOp.Convert, Format = Enum.Parse<ImageFormat>((string)format.SelectedItem!, true), Quality = (int)(quality.Value ?? 90) },
            _ => new ImageJob { Op = ImageOp.Compress, Level = (CompressLevel)Math.Max(0, level.SelectedIndex), CustomQuality = (int)(customQ.Value ?? 75), MaxSide = (int)(maxSide.Value ?? 0), TargetKb = (int)(target.Value ?? 0), AllowWebp = allowWebp.IsChecked == true },
        };
        void JobChanged() { if (opTabs.SelectedIndex <= 2) ImageQueue.CurrentJob = Job(); }
        foreach (var c in new Control[] { byPercent, byPixels, keep, allowWebp }) if (c is Avalonia.Controls.Primitives.ToggleButton t) t.IsCheckedChanged += (_, _) => JobChanged();
        foreach (var n in new[] { percent, width, height, quality, customQ, maxSide, target }) n.ValueChanged += (_, _) => JobChanged();
        foreach (var cb in new[] { format, level }) cb.SelectionChanged += (_, _) => JobChanged();

        // ---------------------------------------------------------------- picture tiles
        Control Tile(ImageItem item)
        {
            var img = new Image { Width = 112, Height = 80, Stretch = Stretch.Uniform };
            _ = item.ThumbAsync().ContinueWith(t => Avalonia.Threading.Dispatcher.UIThread.Post(() => img.Source = t.Result));
            var info = item.Error != null ? item.Error : $"{item.Width}×{item.Height} · {Bytes.Format(item.Bytes)}";
            var after = item.Result != null ? U.Caption($"→ {item.Result.Width}×{item.Result.Height} · {Bytes.Format(item.Result.Data.Length)}") : null;
            var actions = U.Row(0,
                U.IconButton(MaterialIconKind.EyeOutline, "Preview (sizes and result)", () => ImagePreviewWindow.Open(item), 15),
                U.IconButton(MaterialIconKind.ImageEditOutline, "Editing canvas", () => ImageEditorWindow.Open(item.Path), 15),
                U.IconButton(MaterialIconKind.ContentCopy, "Copy this picture", () => _ = ImageQueue.CopyFileImageAsync(item.ResultPath ?? item.Path, item.ResultPath != null ? "Result" : "Picture"), 15),
                U.IconButton(MaterialIconKind.Close, "Remove from the list", () => ImageQueue.Remove(item), 15));
            actions.HorizontalAlignment = HorizontalAlignment.Center;
            var name = new TextBlock { Text = item.Name, FontSize = Ty.X(12), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 116 };
            ToolTip.SetTip(name, item.Path);
            var col = U.Col(2, new Border { Child = img, CornerRadius = new CornerRadius(4), ClipToBounds = true, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) }, name, new TextBlock { Text = info, FontSize = Ty.X(11), Opacity = 0.7 });
            if (after != null) col.Children.Add(after);
            col.Children.Add(actions);
            ((Border)col.Children[0]).PointerPressed += (_, e) => { if (e.ClickCount == 2) ImagePreviewWindow.Open(item); };
            return new Border { Classes = { "card" }, Child = col, Width = 128, Padding = new Thickness(6), Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(8) };
        }

        void Render()
        {
            grid.Children.Clear();
            foreach (var item in ImageQueue.Items) grid.Children.Add(Tile(item));
            count.Text = ImageQueue.Items.Count == 0
                ? "No pictures yet. Browse, paste a copied picture, or drag pictures onto the bar."
                : $"{ImageQueue.Items.Count} picture{(ImageQueue.Items.Count == 1 ? "" : "s")}, {Bytes.Format(ImageQueue.Items.Sum(i => i.Bytes))}";
        }

        // ---------------------------------------------------------------- running
        void ShowResults(IReadOnlyList<(ImageItem Item, string Out, ImageResult R)> done)
        {
            results.Children.Clear();
            if (done.Count == 0) return;
            results.Children.Add(U.Text("Results", 14).Also(t => t.FontWeight = FontWeight.SemiBold));
            foreach (var (item, outPath, r) in done)
            {
                var saved = item.Bytes > 0 ? 100.0 * (item.Bytes - r.Data.Length) / item.Bytes : 0;
                var change = r.Data.Length < item.Bytes ? $"{Bytes.Format(item.Bytes)} → {Bytes.Format(r.Data.Length)} ({saved:0}% smaller)" : $"{Bytes.Format(item.Bytes)} → {Bytes.Format(r.Data.Length)}";
                var row = U.Row(4,
                    new Image { Source = U.Image(ImageItem.ThumbPng(outPath, 64)), Width = 40, Height = 30, Stretch = Stretch.Uniform },
                    U.Col(0, new TextBlock { Text = System.IO.Path.GetFileName(outPath), FontSize = Ty.X(12), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 220 },
                        U.Caption($"{r.Width}×{r.Height} · {change}" + (string.IsNullOrEmpty(r.Note) ? "" : $" · {r.Note}"))),
                    U.IconButton(MaterialIconKind.ContentCopy, "Copy the result (paste it into any app)", () => _ = ImageQueue.CopyImageAsync(ImageJobs.ToPng(r), "Result"), 16),
                    U.IconButton(MaterialIconKind.EyeOutline, "Compare with the original", () => ImagePreviewWindow.Open(item), 16),
                    U.IconButton(MaterialIconKind.ContentSaveOutline, "Save a copy as…", () => _ = SaveAs(outPath), 16),
                    U.IconButton(MaterialIconKind.FolderOpenOutline, "Show in folder", () => AppHost.Platform.ShowInFolder(outPath), 16));
                results.Children.Add(row);
            }
        }

        async Task RunAll()
        {
            if (ImageQueue.Items.Count == 0) throw new InvalidOperationException("Add some pictures first.");
            var job = Job();
            ImageQueue.CurrentJob = job;
            var items = ImageQueue.Items.Where(i => i.Error == null).ToList();
            var done = await Task.Run(() => items.Select(i =>
            {
                var r = ImageJobs.Run(i.Path, job);
                var o = ImageJobs.Save(i.Path, r);
                i.Result = r; i.ResultPath = o;
                return (i, o, r);
            }).ToList());
            Render();
            ShowResults(done);
            var total0 = done.Sum(d => d.i.Bytes); var total1 = done.Sum(d => (long)d.r.Data.Length);
            Toast.Show(job.Op == ImageOp.Compress && total0 > 0
                ? $"Done: {Bytes.Format(total0)} → {Bytes.Format(total1)}. Saved next to the originals."
                : $"Done. {done.Count} file{(done.Count == 1 ? "" : "s")} saved next to the original{(done.Count == 1 ? "" : "s")}.");
        }

        async Task MakePdf()
        {
            if (ImageQueue.Items.Count == 0) throw new InvalidOperationException("Add one or more pictures first.");
            var paths = ImageQueue.Items.Where(i => i.Error == null).Select(i => i.Path).ToList();
            if (pdfOrder.SelectedIndex == 1) paths = paths.OrderBy(p => p, NaturalComparer.Instance).ToList();
            var page = (PdfPageSize)Math.Max(0, pageSize.SelectedIndex);
            var m = (float)(margin.Value ?? 0);
            var outPath = ImageTools.UniqueOutput(paths[0], "_combined", ".pdf");
            await Task.Run(() => ImageJobs.CombineToPdf(paths, outPath, page, m));
            results.Children.Clear();
            results.Children.Add(U.Row(4, U.Icon(MaterialIconKind.FilePdfBox, 22),
                U.Col(0, U.Text(System.IO.Path.GetFileName(outPath), 12), U.Caption($"{paths.Count} page{(paths.Count == 1 ? "" : "s")} · {Bytes.Format(new FileInfo(outPath).Length)}")),
                U.IconButton(MaterialIconKind.OpenInNew, "Open the PDF", () => AppHost.Platform.Open(outPath), 16),
                U.IconButton(MaterialIconKind.ContentSaveOutline, "Save a copy as…", () => _ = SaveAs(outPath), 16),
                U.IconButton(MaterialIconKind.FolderOpenOutline, "Show in folder", () => AppHost.Platform.ShowInFolder(outPath), 16)));
            Toast.Show($"PDF made with {paths.Count} page{(paths.Count == 1 ? "" : "s")}.");
        }

        Button Go(string text, MaterialIconKind icon) => U.BtnAsync(text, RunAll, icon, accent: true);
        opTabs.ItemsSource = new[]
        {
            new TabItem { Header = "Resize", FontSize = Ty.X(14), Content = U.Col(8, U.Row(12, byPercent, byPixels), U.Row(8, percent, U.Text("%")), U.Row(8, U.Text("W"), width, U.Text("H"), height), keep, Go("Resize all", MaterialIconKind.Resize)) },
            new TabItem { Header = "Convert", FontSize = Ty.X(14), Content = U.Col(8, U.Row(8, U.Text("To"), format), U.Row(8, U.Text("Quality"), quality), U.Caption("Quality applies to JPEG and WEBP. Transparent areas become white in JPEG."), Go("Convert all", MaterialIconKind.SwapHorizontal)) },
            new TabItem { Header = "Compress", FontSize = Ty.X(14), Content = U.Col(8, U.Row(8, U.Text("Level"), level), U.Row(8, U.Text("Custom quality"), customQ),
                U.Row(8, U.Text("Longest side (px)"), maxSide), U.Row(8, U.Text("Target size (KB)"), target), allowWebp,
                U.Caption("PNGs stay PNG: the lossy levels reduce colours (up to 256), like popular PNG shrinkers. A file is never made bigger in lossless mode."),
                Go("Compress all", MaterialIconKind.ArrowCollapseAll)) },
            new TabItem { Header = "PDF", FontSize = Ty.X(14), Content = U.Col(8, U.Row(8, U.Text("Page size"), pageSize), U.Row(8, U.Text("Margin (pt)"), margin), U.Row(8, U.Text("Order"), pdfOrder),
                U.Caption("One page per picture. Works with a single picture too."), U.BtnAsync("Make PDF", MakePdf, MaterialIconKind.FilePdfBox, accent: true)) },
        };
        opTabs.SelectionChanged += (_, _) => JobChanged();
        opTabs.SelectedIndex = 2;

        // ---------------------------------------------------------------- adding pictures
        var historyMenu = new Button { Content = U.Icon(MaterialIconKind.ChevronDown, 16), Padding = new Thickness(4, 6) };
        ToolTip.SetTip(historyMenu, "Pick pictures from Clipboard history");
        historyMenu.Click += (_, _) => U.Safe(() =>
        {
            var pics = ImageQueue.HistoryImages();
            var m = new ContextMenu();
            if (pics.Count == 0) m.Items.Add(new MenuItem { Header = "No pictures in Clipboard history yet", IsEnabled = false });
            else
            {
                var all = new MenuItem { Header = $"Add all {pics.Count} recent pictures" };
                all.Click += (_, _) => U.Safe(() => { foreach (var c in pics.Reverse()) ImageQueue.AddPng(File.ReadAllBytes(ImageQueue.HistoryPath(c)), "clipboard"); });
                m.Items.Add(all);
                m.Items.Add(new Separator());
                foreach (var c in pics)
                {
                    var mi = new MenuItem
                    {
                        Header = U.Row(8, new Image { Source = U.ImageFile(ImageQueue.HistoryPath(c)), Width = 48, Height = 32, Stretch = Stretch.Uniform },
                            U.Caption($"{c.ImageWidth}×{c.ImageHeight} · {c.Copied:t}")),
                    };
                    mi.Click += (_, _) => U.Safe(() => ImageQueue.AddPng(File.ReadAllBytes(ImageQueue.HistoryPath(c)), "clipboard"));
                    m.Items.Add(mi);
                }
            }
            m.Open(historyMenu);
        });
        var toolbar = U.Wrap(
            U.BtnAsync("Browse…", async () =>
            {
                var picked = await ToolHooks.PickFiles(new[] { ImageTypes }, multiple: true);
                var (a, s) = ImageQueue.Add(picked);
                if (s > 0) Toast.Show($"Skipped {s} file{(s == 1 ? "" : "s")} that aren't pictures.");
            }, MaterialIconKind.FolderImage),
            U.BtnAsync("Paste", async () => Toast.Show(await ImageQueue.PasteFromClipboardAsync()), MaterialIconKind.ContentPaste).Also(b => ToolTip.SetTip(b, "Paste the picture you copied (or the newest one in Clipboard history). Press again to add more.")),
            historyMenu,
            U.Btn("Remove all", () => { ImageQueue.Clear(); results.Children.Clear(); }, MaterialIconKind.DeleteSweepOutline));
        foreach (var c in toolbar.Children) c.Margin = new Thickness(0, 0, 6, 6);

        Render();
        var root = U.Col(8, toolbar, count, U.Scroll(grid, 330), opTabs, results,
            U.Caption("Results are saved beside the originals (pasted pictures: Pictures › Ledge › Pasted images) with _resized, _compressed or a new extension. Nothing is overwritten."));
        JobChanged();
        return U.WhileAttached(root, () => ImageQueue.Changed += Render, () => ImageQueue.Changed -= Render);
    }

    public static async Task SaveAs(string path)
    {
        var sp = App.Bar?.StorageProvider;
        if (sp == null) return;
        var ext = System.IO.Path.GetExtension(path);
        var file = await BarWindow.HoldPopup(() => sp.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = System.IO.Path.GetFileName(path),
            DefaultExtension = ext.TrimStart('.'),
            FileTypeChoices = new[] { new FilePickerFileType(ext.TrimStart('.').ToUpperInvariant() + " file") { Patterns = new[] { "*" + ext } } },
        }));
        if (file?.TryGetLocalPath() is { } dest)
        {
            File.Copy(path, dest, overwrite: true);
            Toast.Show("Saved " + System.IO.Path.GetFileName(dest));
        }
    }
}
