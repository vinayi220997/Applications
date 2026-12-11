using SkiaSharp;

namespace Ledge.Core;

// =====================================================================================================
//  Screenshots and screen text (OCR): options, files, history and the small rules the UI relies on.
//  Capturing pixels and running OCR are platform work (Windows GDI + Windows.Media.Ocr).
// =====================================================================================================

public sealed class ScreenshotOptions
{
    public ImageFormat Format { get; set; } = ImageFormat.Png;
    /// <summary>JPEG / WEBP quality, 10–100.</summary>
    public int Quality { get; set; } = 90;
    /// <summary>Where screenshots are saved; empty = Pictures\Ledge Screenshots.</summary>
    public string Folder { get; set; } = "";
    /// <summary>Save every capture straight away (otherwise only when you press Save).</summary>
    public bool AutoSave { get; set; } = true;
    public bool CopyToClipboard { get; set; } = true;
    public bool ShowPreview { get; set; } = true;
    /// <summary>Several separate areas become separate pictures (otherwise one picture with the rest transparent).</summary>
    public bool SeparateAreas { get; set; }
    /// <summary>Seconds to wait before capturing (0, 3, 5 or 10).</summary>
    public int DelaySeconds { get; set; }

    public void Normalize()
    {
        Quality = Math.Clamp(Quality, 10, 100);
        if (DelaySeconds is not (0 or 3 or 5 or 10)) DelaySeconds = 0;
        Folder = (Folder ?? "").Trim();
    }

    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) is { Length: > 0 } p ? p : AppPaths.DataDir, "Ledge Screenshots");
    public string FolderOrDefault => Folder.Length > 0 ? Folder : DefaultFolder;
}

public sealed class OcrOptions
{
    /// <summary>Language tag such as "en-US" or "eng"; empty = automatic.</summary>
    public string Language { get; set; } = "";
    /// <summary>With no language chosen, try each installed language and keep the best reading.</summary>
    public bool AutoDetect { get; set; } = true;
    public bool AutoCopy { get; set; }
    public bool KeepHistory { get; set; } = true;
    public int HistoryLimit { get; set; } = 50;
    /// <summary>Keep line breaks as on screen (off: join lines of one paragraph).</summary>
    public bool KeepLineBreaks { get; set; } = true;
    /// <summary>Level tilted text before reading it (4-point polygons are always straightened with perspective).</summary>
    public bool Straighten { get; set; } = true;
    /// <summary>When little text is found, also try the picture turned sideways and upside down.</summary>
    public bool TryRotations { get; set; } = true;

    public void Normalize()
    {
        Language = (Language ?? "").Trim();
        HistoryLimit = Math.Clamp(HistoryLimit, 5, 500);
    }
}

public sealed record OcrLanguage(string Tag, string Name);

public sealed class OcrOutcome
{
    public string Text { get; init; } = "";
    public string Language { get; init; } = "";
    /// <summary>"Windows OCR" or "Tesseract".</summary>
    public string Engine { get; init; } = "";
    public int Lines { get; init; }
    /// <summary>Mean word confidence 0–100 when the engine reports it (Tesseract does, Windows OCR doesn't).</summary>
    public double? Confidence { get; init; }
    public string? Error { get; init; }
}

public sealed class OcrEntry
{
    public DateTime Time { get; set; }
    public string Text { get; set; } = "";
    public string Language { get; set; } = "";
    /// <summary>"Area", "Full screen", "Image file", "Clipboard", "Screenshot".</summary>
    public string Source { get; set; } = "";
    /// <summary>The captured picture (in the OCR folder), so you can extract again; may be gone.</summary>
    public string? ImagePath { get; set; }
}

/// <summary>Screen text history: newest last, capped; pictures kept beside it and removed with their entry.</summary>
public sealed class OcrHistory
{
    readonly string? _path;
    public List<OcrEntry> Items { get; private set; }
    public event Action? Changed;

    public OcrHistory(string? path) { _path = path; Items = path != null ? JsonStore.Load<List<OcrEntry>>(path) : new(); }

    public static string ImageDir => Path.Combine(AppPaths.DataDir, "ocr");

    public OcrEntry Add(OcrEntry e, int limit)
    {
        Items.Add(e);
        while (Items.Count > Math.Max(1, limit)) { DeleteImage(Items[0]); Items.RemoveAt(0); }
        Save();
        return e;
    }

    public void Remove(OcrEntry e) { if (Items.Remove(e)) { DeleteImage(e); Save(); } }

    public void Clear()
    {
        foreach (var e in Items) DeleteImage(e);
        Items.Clear();
        Save();
    }

    static void DeleteImage(OcrEntry e)
    {
        try { if (e.ImagePath != null && e.ImagePath.StartsWith(ImageDir, StringComparison.OrdinalIgnoreCase) && File.Exists(e.ImagePath)) File.Delete(e.ImagePath); } catch { }
    }

    public void Save()
    {
        if (_path != null) JsonStore.Save(_path, Items);
        Changed?.Invoke();
    }
}

public static class OcrText
{
    /// <summary>Tidies OCR output: one kind of line break, no trailing spaces, at most one empty line in a row;
    /// with <paramref name="keepLines"/> off, lines of a paragraph are joined (a hyphen at a line end is kept as a joined word).</summary>
    public static string Clean(string text, bool keepLines = true)
    {
        var lines = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace("\f", "").Split('\n').Select(l => l.TrimEnd()).ToList();
        var outLines = new List<string>();
        foreach (var l in lines)
        {
            if (l.Length == 0 && (outLines.Count == 0 || outLines[^1].Length == 0)) continue;
            outLines.Add(l);
        }
        while (outLines.Count > 0 && outLines[^1].Length == 0) outLines.RemoveAt(outLines.Count - 1);
        if (keepLines) return string.Join(Environment.NewLine, outLines);
        var paras = new List<string>();
        var cur = "";
        foreach (var l in outLines)
        {
            if (l.Length == 0) { if (cur.Length > 0) paras.Add(cur); cur = ""; continue; }
            if (cur.Length == 0) cur = l.TrimStart();
            else if (cur.EndsWith('-') && cur.Length > 1 && char.IsLetter(cur[^2])) cur = cur[..^1] + l.TrimStart();
            else cur += " " + l.TrimStart();
        }
        if (cur.Length > 0) paras.Add(cur);
        return string.Join(Environment.NewLine + Environment.NewLine, paras);
    }

    /// <summary>How believable a reading is, for choosing between languages: letters and digits inside real-looking
    /// words count, stray symbols and one-letter fragments count against it.</summary>
    public static double Score(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        double score = 0;
        foreach (var w in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            int good = w.Count(char.IsLetterOrDigit), bad = w.Count(c => !char.IsLetterOrDigit(c) && !".,;:!?'\"()-–—%/&@#€$₹£+*=".Contains(c));
            if (good >= 2) score += good;
            else if (good == 1) score += 0.25;
            score -= bad * 1.5;
            if (w.Contains('\uFFFD')) score -= 3;
            // accented Latin letters (é, ä, ñ…) only come out of a reader that knows the language
            score += 0.5 * w.Count(c => c is >= '\u00C0' and <= '\u024F' && char.IsLetter(c));
        }
        return score;
    }

    /// <summary>Text from Tesseract's TSV output (words with confidence), with the mean confidence of its words.</summary>
    public static (string Text, double Confidence, int Lines) FromTsv(string tsv)
    {
        var lines = new List<string>(); var confs = new List<double>();
        (int B, int P, int L)? key = null; (int B, int P)? para = null;
        var cur = new List<string>();
        foreach (var row in tsv.Split('\n').Skip(1))
        {
            var c = row.TrimEnd('\r').Split('\t');
            if (c.Length < 12 || c[0] != "5") continue;
            var text = c[11].Trim();
            if (text.Length == 0) continue;
            int b = int.Parse(c[2]), pa = int.Parse(c[3]), l = int.Parse(c[4]);
            if (key != (b, pa, l))
            {
                if (cur.Count > 0) lines.Add(string.Join(" ", cur));
                cur.Clear();
                if (para != null && para != (b, pa)) lines.Add("");
                key = (b, pa, l); para = (b, pa);
            }
            cur.Add(text);
            if (double.TryParse(c[10], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var conf) && conf >= 0) confs.Add(conf);
        }
        if (cur.Count > 0) lines.Add(string.Join(" ", cur));
        return (string.Join("\n", lines), confs.Count > 0 ? confs.Average() : 0, lines.Count(x => x.Length > 0));
    }

    /// <summary>The best of several readings (the first wins a tie, so the preferred language goes first).</summary>
    public static OcrOutcome Best(IEnumerable<OcrOutcome> readings)
    {
        var ok = readings.Where(r => r.Error == null).ToList();
        // with confidences from the engine, trust those (the text score breaks near-ties)
        var useConf = ok.Count > 0 && ok.All(r => r.Confidence != null);
        OcrOutcome? best = null; double bestScore = double.MinValue;
        foreach (var r in ok)
        {
            var s = useConf ? r.Confidence!.Value * 10 + Math.Min(Score(r.Text), 9) * 0.1 : Score(r.Text);
            if (s > bestScore + 0.001) { best = r; bestScore = s; }
        }
        return best ?? readings.FirstOrDefault() ?? new OcrOutcome { Error = "No OCR language is available." };
    }
}

public sealed record CaptureFile(string Path, DateTime Time, long Bytes);

public static class Screenshots
{
    static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".webp", ".bmp" };

    public static string Extension(ImageFormat f) => f switch { ImageFormat.Jpeg => ".jpg", ImageFormat.Webp => ".webp", ImageFormat.Bmp => ".bmp", _ => ".png" };

    /// <summary>"Screenshot 2026-12-04 154210.png", with " (2)" etc. if that name is taken.</summary>
    public static string NewPath(string folder, ImageFormat f, DateTime now)
    {
        Directory.CreateDirectory(folder);
        var stem = $"Screenshot {now:yyyy-MM-dd HHmmss}";
        var p = Path.Combine(folder, stem + Extension(f));
        for (var i = 2; File.Exists(p); i++) p = Path.Combine(folder, $"{stem} ({i}){Extension(f)}");
        return p;
    }

    public static string Save(SKBitmap bmp, string folder, ScreenshotOptions o, DateTime now)
    {
        var path = NewPath(folder, o.Format, now);
        File.WriteAllBytes(path, ImageTools.Encode(bmp, o.Format, o.Quality));
        return path;
    }

    /// <summary>Pictures in the folder, newest first.</summary>
    public static List<CaptureFile> List(string folder)
    {
        if (!Directory.Exists(folder)) return new();
        return new DirectoryInfo(folder).EnumerateFiles()
            .Where(f => Exts.Contains(f.Extension.ToLowerInvariant()))
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => new CaptureFile(f.FullName, f.LastWriteTime, f.Length)).ToList();
    }

    /// <summary>Normalizes a dragged box (any corner order) and clips it to the screen; null if smaller than <paramref name="min"/>.</summary>
    public static (int X, int Y, int W, int H)? Box(double x1, double y1, double x2, double y2, (int X, int Y, int W, int H) bounds, int min = 4)
    {
        var l = (int)Math.Floor(Math.Max(Math.Min(x1, x2), bounds.X));
        var t = (int)Math.Floor(Math.Max(Math.Min(y1, y2), bounds.Y));
        var r = (int)Math.Ceiling(Math.Min(Math.Max(x1, x2), bounds.X + bounds.W));
        var b = (int)Math.Ceiling(Math.Min(Math.Max(y1, y2), bounds.Y + bounds.H));
        return r - l >= min && b - t >= min ? (l, t, r - l, b - t) : null;
    }

    public static SKBitmap Crop(SKBitmap src, int x, int y, int w, int h)
    {
        var dst = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var c = new SKCanvas(dst);
        c.DrawBitmap(src, new SKRect(x, y, x + w, y + h), new SKRect(0, 0, w, h));
        return dst;
    }

    /// <summary>OCR reads small text better when it's bigger: pictures under 1000 px tall are scaled up (×2 or ×3).</summary>
    public static SKBitmap PrepareForOcr(SKBitmap src)
    {
        var f = src.Height < 300 ? 3 : src.Height < 1000 && src.Width < 2500 ? 2 : 1;
        if (f == 1) return src.Copy();
        return src.Resize(new SKImageInfo(src.Width * f, src.Height * f, SKColorType.Rgba8888, SKAlphaType.Premul), SKFilterQuality.High)!;
    }
}

public sealed record FolderUsage(string Name, string Path, long Bytes, int Files);

public static class StorageUsage
{
    public static FolderUsage Measure(string name, string path)
    {
        long bytes = 0; int files = 0;
        try
        {
            if (File.Exists(path)) return new(name, path, new FileInfo(path).Length, 1);
            if (Directory.Exists(path))
                foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                { bytes += f.Length; files++; }
        }
        catch { }
        return new(name, path, bytes, files);
    }

    public static string Size(long b) => b < 1024 ? $"{b} B" : b < 1024 * 1024 ? $"{b / 1024.0:0.#} KB" : b < 1024L * 1024 * 1024 ? $"{b / 1048576.0:0.#} MB" : $"{b / 1073741824.0:0.##} GB";

    /// <summary>Deletes everything inside <paramref name="dir"/> (not the folder); returns bytes freed. Files in use are skipped.</summary>
    public static long ClearFolder(string dir)
    {
        long freed = 0;
        if (!Directory.Exists(dir)) return 0;
        foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).ToList())
            try { var len = f.Length; f.Delete(); freed += len; } catch { }
        foreach (var d in new DirectoryInfo(dir).EnumerateDirectories().ToList())
            try { d.Delete(true); } catch { }
        return freed;
    }

    /// <summary>Ledge's own scratch folder (picture previews, OCR copies being read, files being converted).</summary>
    public static string TempDir { get { var d = Path.Combine(Path.GetTempPath(), "Ledge"); Directory.CreateDirectory(d); return d; } }
}
