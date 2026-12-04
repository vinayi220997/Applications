using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ledge.Core;
using SkiaSharp;

namespace Ledge.App.Ui.Images;

/// <summary>One picture waiting in the Image tool: where it is, its thumbnail, and the last result made from it.</summary>
public sealed class ImageItem
{
    public string Path { get; }
    public bool Pasted { get; init; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public long Bytes { get; private set; }
    public Bitmap? Thumb { get; private set; }
    public string? Error { get; private set; }
    public ImageResult? Result { get; set; }
    public string? ResultPath { get; set; }
    public string Name => System.IO.Path.GetFileName(Path);

    public ImageItem(string path) { Path = path; Refresh(); }

    public void Refresh()
    {
        try
        {
            (Width, Height) = ImageTools.Size(Path);
            Bytes = new FileInfo(Path).Length;
            Error = null;
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    /// <summary>Loads the thumbnail off the UI thread (once).</summary>
    public async Task<Bitmap?> ThumbAsync(int width = 200)
    {
        if (Thumb != null || Error != null) return Thumb;
        var png = await Task.Run(() => ThumbPng(Path, width));
        if (png != null) Thumb = U.Image(png);
        return Thumb;
    }

    public static byte[]? ThumbPng(string path, int width)
    {
        try
        {
            using var bmp = ImageTools.Load(path);
            var k = Math.Min(1.0, width / (double)Math.Max(bmp.Width, bmp.Height));
            using var small = ImageJobs.ResizeBitmap(bmp, Math.Max(1, (int)(bmp.Width * k)), Math.Max(1, (int)(bmp.Height * k)));
            return ImageTools.Encode(small, ImageFormat.Png, 100);
        }
        catch { return null; }
    }
}

/// <summary>The Image tool's list of pictures. Shared by the popup, the expanded panel tab and the preview/editor windows.</summary>
public static class ImageQueue
{
    public static readonly List<ImageItem> Items = new();
    public static event Action? Changed;
    /// <summary>The settings the Image tool shows right now (the preview window explains and previews these).</summary>
    public static ImageJob CurrentJob { get; set; } = new();

    public static string PastedDir
    {
        get
        {
            var pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            var dir = string.IsNullOrEmpty(pics)
                ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ledge", "Pasted images")
                : System.IO.Path.Combine(pics, "Ledge", "Pasted images");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static void Raise() { if (Dispatcher.UIThread.CheckAccess()) Changed?.Invoke(); else Dispatcher.UIThread.Post(() => Changed?.Invoke()); }

    /// <summary>Adds image files (others are skipped). Returns how many were added and how many skipped.</summary>
    public static (int Added, int Skipped) Add(IEnumerable<string> paths)
    {
        int added = 0, skipped = 0;
        foreach (var p in paths)
        {
            if (!ImageTools.IsImage(p) || !File.Exists(p)) { skipped++; continue; }
            if (Items.Any(i => string.Equals(i.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
            Items.Add(new ImageItem(p));
            added++;
        }
        if (added > 0) Raise();
        return (added, skipped);
    }

    /// <summary>Saves pasted PNG bytes as a file (Pictures\Ledge\Pasted images) and adds it.</summary>
    public static ImageItem AddPng(byte[] png, string label = "pasted")
    {
        using (var check = SKBitmap.Decode(png)) if (check == null) throw new InvalidDataException("That clipboard item isn't a readable picture.");
        var name = $"{label}-{DateTime.Now:yyyyMMdd-HHmmss}";
        var path = ImageTools.UniqueOutput(System.IO.Path.Combine(PastedDir, name + ".png"), "", ".png");
        File.WriteAllBytes(path, png);
        var item = new ImageItem(path) { Pasted = true };
        Items.Add(item);
        Raise();
        return item;
    }

    public static void Remove(ImageItem item) { if (Items.Remove(item)) Raise(); }
    public static void Clear() { if (Items.Count == 0) return; Items.Clear(); Raise(); }

    /// <summary>Recent pictures in Clipboard history (newest first).</summary>
    public static IReadOnlyList<ClipItem> HistoryImages(int max = 12) =>
        AppHost.Clipboard.Items.Where(i => i.Kind == ClipKind.Image && i.ImageFile != null && File.Exists(System.IO.Path.Combine(AppHost.Clipboard.ImageDir, i.ImageFile)))
            .OrderByDescending(i => i.Copied).Take(max).ToList();

    public static string HistoryPath(ClipItem c) => System.IO.Path.Combine(AppHost.Clipboard.ImageDir, c.ImageFile!);

    /// <summary>
    /// Paste button: the picture on the clipboard, or image files copied in Explorer, or else the newest picture in
    /// Clipboard history. Returns what happened, for the toast.
    /// </summary>
    public static async Task<string> PasteFromClipboardAsync()
    {
        var files = await AppHost.Platform.GetClipboardFilesAsync();
        var images = files.Where(ImageTools.IsImage).ToList();
        if (images.Count > 0) { var (a, _) = Add(images); return a == 0 ? "Those pictures are already in the list." : $"Added {a} copied picture{(a == 1 ? "" : "s")}."; }
        var png = await AppHost.Platform.GetClipboardImageAsync();
        if (png != null) { AddPng(png); return "Pasted the picture from the clipboard."; }
        var last = HistoryImages(1).FirstOrDefault();
        if (last != null) { AddPng(File.ReadAllBytes(HistoryPath(last)), "clipboard"); return "No picture on the clipboard right now; added the newest picture from Clipboard history."; }
        throw new InvalidOperationException("There's no picture on the clipboard or in Clipboard history. Copy an image first.");
    }

    public static async Task<bool> CopyImageAsync(byte[] png, string what)
    {
        try
        {
            await AppHost.Platform.SetClipboardImageAsync(png, addToHistory: true);
            Toast.Show($"{what} copied. Paste it anywhere with Ctrl+V.");
            return true;
        }
        catch (Exception ex)
        {
            Toast.Show("Couldn't copy the image: " + ex.Message, error: true);
            return false;
        }
    }

    public static Task<bool> CopyFileImageAsync(string path, string what)
    {
        try
        {
            byte[] png;
            if (ImageTools.FormatOf(path) == ImageFormat.Png && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) png = File.ReadAllBytes(path);
            else { using var b = ImageTools.Load(path); png = ImageTools.Encode(b, ImageFormat.Png, 100); }
            return CopyImageAsync(png, what);
        }
        catch (Exception ex) { Toast.Show("Couldn't copy the image: " + ex.Message, error: true); return Task.FromResult(false); }
    }
}
