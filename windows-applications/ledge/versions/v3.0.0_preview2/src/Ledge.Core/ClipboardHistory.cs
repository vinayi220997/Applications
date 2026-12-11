using System.Text.RegularExpressions;

namespace Ledge.Core;

public enum ClipKind { Text, Url, Color, Image, Files, Html, Rtf }

public sealed class ClipItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ClipKind Kind { get; set; }
    /// <summary>Plain text for text/url/color; for html/rtf the plain-text fallback.</summary>
    public string? Text { get; set; }
    /// <summary>Raw HTML or RTF payload when the source offered one.</summary>
    public string? RichData { get; set; }
    public List<string>? Files { get; set; }
    /// <summary>File name (inside the clips folder) of a PNG for image items.</summary>
    public string? ImageFile { get; set; }
    /// <summary>Files items: a small PNG preview (the first picture, or the first file's icon) inside the clips folder.</summary>
    public string? ThumbFile { get; set; }
    /// <summary>Files items: total size of the copied files in bytes (0 when unknown, e.g. folders).</summary>
    public long FileBytes { get; set; }
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }
    public DateTime Copied { get; set; } = DateTime.Now;
    public bool Pinned { get; set; }
    public bool Sensitive { get; set; }

    public string Fingerprint => Kind switch
    {
        ClipKind.Files => "F:" + string.Join("|", Files ?? new()),
        ClipKind.Image => "I:" + (ImageFile ?? ""),
        _ => "T:" + Text,
    };

    public string Preview(bool maskSensitive, int max = 120)
    {
        if (Sensitive && maskSensitive) return new string('•', Math.Min(12, Text?.Length ?? 8));
        var s = Kind switch
        {
            ClipKind.Files => (Files is { Count: 1 } ? Files[0] : $"{Files?.Count ?? 0} files: " + string.Join(", ", (Files ?? new()).Select(Path.GetFileName)))
                + (FileBytes > 0 ? $" ({ClipFiles.Size(FileBytes)})" : ""),
            ClipKind.Image => $"Image {ImageWidth}×{ImageHeight}",
            _ => Text ?? "",
        };
        s = s.Replace("\r\n", " ").Replace("\r", " ").Replace("\n", " ").Trim();
        return s.Length > max ? s[..max] + "…" : s;
    }
}

public static class ClipClassifier
{
    static readonly Regex HexColor = new(@"^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$");
    static readonly Regex RgbColor = new(@"^rgba?\(\s*\d{1,3}\s*,\s*\d{1,3}\s*,\s*\d{1,3}\s*(,\s*(0|1|0?\.\d+)\s*)?\)$", RegexOptions.IgnoreCase);
    // Same public rule the original documents: 8-128 chars with upper, lower, digit and a symbol.
    static readonly Regex Password = new(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[#?!@$%^&*\-+_=.,;:~]).{8,128}$");

    public static ClipKind ClassifyText(string text)
    {
        var t = text.Trim();
        if (IsUrl(t)) return ClipKind.Url;
        if (HexColor.IsMatch(t) || RgbColor.IsMatch(t)) return ClipKind.Color;
        return ClipKind.Text;
    }

    public static bool IsUrl(string text)
    {
        var t = text.Trim();
        if (t.Contains(' ') || t.Contains('\n')) return false;
        return Uri.TryCreate(t, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) && u.Host.Contains('.');
    }

    public static bool LooksLikePassword(string text)
    {
        var t = text.Trim();
        if (t.Contains(' ') || t.Contains('\n') || IsUrl(t)) return false;
        return Password.IsMatch(t);
    }

    public static ClipItem FromText(string text, string? html = null, string? rtf = null)
    {
        var kind = ClassifyText(text);
        if (kind == ClipKind.Text && html != null) kind = ClipKind.Html;
        else if (kind == ClipKind.Text && rtf != null) kind = ClipKind.Rtf;
        return new ClipItem { Kind = kind, Text = text, RichData = html ?? rtf, Sensitive = LooksLikePassword(text) };
    }
}

/// <summary>Clipboard history with pinning, de-duplication, a size limit and persistence.</summary>
public sealed class ClipboardHistory
{
    readonly string _path;
    readonly string _imageDir;
    List<ClipItem> _items;

    public int Limit { get; set; }
    public event Action? Changed;

    public ClipboardHistory(int limit = 100, string? path = null)
    {
        Limit = limit;
        _path = path ?? AppPaths.File("clipboard.json");
        _imageDir = Path.Combine(Path.GetDirectoryName(_path)!, "clips");
        Directory.CreateDirectory(_imageDir);
        _items = JsonStore.Load<List<ClipItem>>(_path);
    }

    public string ImageDir => _imageDir;

    /// <summary>Pinned first, then newest first.</summary>
    public IReadOnlyList<ClipItem> Items => _items.OrderByDescending(i => i.Pinned).ThenByDescending(i => i.Copied).ToList();

    public string SaveImage(byte[] png)
    {
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png))[..16];
        var name = hash + ".png";
        var full = Path.Combine(_imageDir, name);
        if (!File.Exists(full)) File.WriteAllBytes(full, png);
        return name;
    }

    public ClipItem Add(ClipItem item)
    {
        if (item.Kind is ClipKind.Text or ClipKind.Url or ClipKind.Color or ClipKind.Html or ClipKind.Rtf && string.IsNullOrEmpty(item.Text))
            return item;
        var existing = _items.FirstOrDefault(i => i.Fingerprint == item.Fingerprint);
        if (existing != null)
        {
            existing.Copied = item.Copied;
            Save();
            return existing;
        }
        _items.Add(item);
        Trim();
        Save();
        return item;
    }

    void Trim()
    {
        var unpinned = _items.Where(i => !i.Pinned).OrderByDescending(i => i.Copied).ToList();
        foreach (var old in unpinned.Skip(Limit)) Delete(old, save: false);
    }

    public void Remove(string id)
    {
        var item = _items.FirstOrDefault(i => i.Id == id);
        if (item != null) Delete(item, save: true);
    }

    void Delete(ClipItem item, bool save)
    {
        _items.Remove(item);
        foreach (var f in new[] { item.ImageFile, item.ThumbFile })
            if (f != null && _items.All(i => i.ImageFile != f && i.ThumbFile != f))
                try { File.Delete(Path.Combine(_imageDir, f)); } catch { }
        if (save) Save();
    }

    public void TogglePin(string id)
    {
        var item = _items.FirstOrDefault(i => i.Id == id);
        if (item == null) return;
        item.Pinned = !item.Pinned;
        Trim();
        Save();
    }

    /// <summary>Clears everything except pinned items.</summary>
    public void Clear()
    {
        foreach (var i in _items.Where(i => !i.Pinned).ToList()) Delete(i, save: false);
        Save();
    }

    public IReadOnlyList<ClipItem> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return Items;
        return Items.Where(i => !i.Sensitive && i.Preview(false, int.MaxValue).Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    void Save()
    {
        JsonStore.Save(_path, _items);
        Changed?.Invoke();
    }
}

/// <summary>Helpers for files copied in Explorer: picture detection, previews and sizes.</summary>
public static class ClipFiles
{
    static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico", ".heic", ".tif", ".tiff" };
    public const long MaxImageBytes = 40L * 1024 * 1024;

    public static bool IsImage(string path) => ImageExt.Contains(Path.GetExtension(path));

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024:0.#} MB",
        _ => $"{bytes / 1024.0 / 1024 / 1024:0.##} GB",
    };

    public static long TotalBytes(IEnumerable<string> files)
    {
        long total = 0;
        foreach (var f in files) try { if (File.Exists(f)) total += new FileInfo(f).Length; } catch { }
        return total;
    }

    /// <summary>The picture file as PNG (null if it isn't a readable picture or is over 40 MB).</summary>
    public static byte[]? LoadPng(string path)
    {
        try
        {
            if (!IsImage(path) || !File.Exists(path) || new FileInfo(path).Length > MaxImageBytes) return null;
            using var bmp = SkiaSharp.SKBitmap.Decode(path);
            if (bmp == null) return null;
            using var img = SkiaSharp.SKImage.FromBitmap(bmp);
            return img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();
        }
        catch { return null; }
    }

    /// <summary>A preview PNG at most <paramref name="max"/> px on its longest side for the first picture among the files.</summary>
    public static byte[]? Thumbnail(IEnumerable<string> files, int max = 256)
    {
        foreach (var f in files.Where(IsImage).Take(3))
        {
            try
            {
                if (!File.Exists(f) || new FileInfo(f).Length > MaxImageBytes) continue;
                using var bmp = SkiaSharp.SKBitmap.Decode(f);
                if (bmp == null) continue;
                var k = Math.Min(1.0, (double)max / Math.Max(bmp.Width, bmp.Height));
                using var small = bmp.Resize(new SkiaSharp.SKImageInfo(Math.Max(1, (int)(bmp.Width * k)), Math.Max(1, (int)(bmp.Height * k))), SkiaSharp.SKFilterQuality.Medium);
                if (small == null) continue;
                using var img = SkiaSharp.SKImage.FromBitmap(small);
                return img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90).ToArray();
            }
            catch { }
        }
        return null;
    }
}
