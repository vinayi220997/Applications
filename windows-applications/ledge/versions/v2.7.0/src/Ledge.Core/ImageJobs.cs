using SkiaSharp;

namespace Ledge.Core;

public enum ImageOp { Resize, Convert, Compress }
public enum CompressLevel { Lossless, Light, Balanced, Strong, Custom }
public enum PdfPageSize { ImageSize, A4, Letter }

/// <summary>Everything the Image tool can be asked to do to one picture, in one place, so the preview can show the exact result.</summary>
public sealed record ImageJob
{
    public ImageOp Op { get; init; } = ImageOp.Compress;
    // resize
    public bool ByPercent { get; init; } = true;
    public double Percent { get; init; } = 50;
    public int? Width { get; init; }
    public int? Height { get; init; }
    public bool KeepAspect { get; init; } = true;
    // convert
    public ImageFormat Format { get; init; } = ImageFormat.Png;
    public int Quality { get; init; } = 90;
    // compress
    public CompressLevel Level { get; init; } = CompressLevel.Balanced;
    public int CustomQuality { get; init; } = 75;
    /// <summary>Optional largest side for compression (0 = keep size).</summary>
    public int MaxSide { get; init; }
    /// <summary>Optional target size in KB for compression (0 = none). The quality is searched to get under it.</summary>
    public int TargetKb { get; init; }
    /// <summary>Allow switching PNG/BMP to WEBP when that is clearly smaller.</summary>
    public bool AllowWebp { get; init; }

    public string Describe() => Op switch
    {
        ImageOp.Resize => ByPercent ? $"Resize to {Percent:0.#}%" : $"Resize to {(Width?.ToString() ?? "auto")} × {(Height?.ToString() ?? "auto")} px{(KeepAspect ? ", keep aspect ratio" : "")}",
        ImageOp.Convert => $"Convert to {Format.ToString().ToUpperInvariant()}" + (Format is ImageFormat.Jpeg or ImageFormat.Webp ? $", quality {Quality}" : ""),
        _ => "Compress: " + (Level switch
        {
            CompressLevel.Lossless => "lossless (no quality loss)",
            CompressLevel.Light => "light (quality 90)",
            CompressLevel.Balanced => "balanced (quality 80)",
            CompressLevel.Strong => "strong (quality 60)",
            _ => $"quality {CustomQuality}",
        }) + (MaxSide > 0 ? $", longest side {MaxSide} px" : "") + (TargetKb > 0 ? $", target {TargetKb} KB" : "") + (AllowWebp ? ", WEBP allowed" : ""),
    };
}

/// <summary>A processed image held in memory: what would be written, its format and size.</summary>
public sealed record ImageResult(byte[] Data, ImageFormat Format, int Width, int Height, string Suffix, string Note = "")
{
    public string Extension => ImageTools.Extension(Format);
}

public static class ImageJobs
{
    public static int QualityOf(CompressLevel l, int custom) => l switch
    {
        CompressLevel.Light => 90, CompressLevel.Balanced => 80, CompressLevel.Strong => 60, CompressLevel.Custom => Math.Clamp(custom, 1, 100), _ => 100,
    };

    /// <summary>Runs a job on a file (decodes it once).</summary>
    public static ImageResult Run(string path, ImageJob job)
    {
        using var bmp = ImageTools.Load(path);
        return Run(bmp, ImageTools.FormatOf(path), new FileInfo(path).Length, job, () => File.ReadAllBytes(path));
    }

    /// <summary>Runs a job on a decoded picture. <paramref name="original"/> gives the source bytes when the result must not grow.</summary>
    public static ImageResult Run(SKBitmap src, ImageFormat srcFormat, long srcBytes, ImageJob job, Func<byte[]>? original = null)
    {
        switch (job.Op)
        {
            case ImageOp.Resize:
            {
                var (tw, th) = job.ByPercent
                    ? ImageTools.TargetSize(src.Width, src.Height, null, null, job.Percent, true)
                    : ImageTools.TargetSize(src.Width, src.Height, job.Width is > 0 ? job.Width : null, job.Height is > 0 ? job.Height : null, null, job.KeepAspect);
                using var r = ResizeBitmap(src, tw, th);
                var fmt = srcFormat;
                return new ImageResult(ImageTools.Encode(r, fmt, fmt == ImageFormat.Png ? 100 : 92), fmt, tw, th, "_resized");
            }
            case ImageOp.Convert:
                return new ImageResult(ImageTools.Encode(src, job.Format, job.Quality), job.Format, src.Width, src.Height, "");
            default:
                return Compress(src, srcFormat, srcBytes, job, original);
        }
    }

    public static SKBitmap ResizeBitmap(SKBitmap src, int w, int h)
    {
        if (w == src.Width && h == src.Height) return src.Copy();
        // downscaling a lot in one step aliases; halve first (mip-style), then do the last step at high quality
        var cur = src;
        var owned = false;
        while (cur.Width / 2 >= w * 2 && cur.Height / 2 >= h * 2)
        {
            var half = cur.Resize(new SKImageInfo(cur.Width / 2, cur.Height / 2, SKColorType.Rgba8888, SKAlphaType.Premul), SKFilterQuality.Medium)!;
            if (owned) cur.Dispose();
            cur = half; owned = true;
        }
        var outBmp = cur.Resize(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul), SKFilterQuality.High)
            ?? throw new InvalidOperationException("Resize failed");
        if (owned) cur.Dispose();
        return outBmp;
    }

    static ImageResult Compress(SKBitmap src0, ImageFormat srcFormat, long srcBytes, ImageJob job, Func<byte[]>? original)
    {
        SKBitmap src = src0;
        var scaled = false;
        if (job.MaxSide > 0 && Math.Max(src0.Width, src0.Height) > job.MaxSide)
        {
            var k = job.MaxSide / (double)Math.Max(src0.Width, src0.Height);
            src = ResizeBitmap(src0, Math.Max(1, (int)Math.Round(src0.Width * k)), Math.Max(1, (int)Math.Round(src0.Height * k)));
            scaled = true;
        }
        try
        {
            var fmt = srcFormat == ImageFormat.Bmp ? ImageFormat.Png : srcFormat;
            var lossless = job.Level == CompressLevel.Lossless && job.TargetKb <= 0;
            var q = QualityOf(job.Level, job.CustomQuality);
            var candidates = new List<(byte[] Data, ImageFormat Fmt, string Note)>();
            if (lossless)
            {
                if (fmt == ImageFormat.Png) { candidates.Add((PngOptimizer.Lossless(src), ImageFormat.Png, "lossless PNG")); }
                else if (fmt == ImageFormat.Webp) candidates.Add((ImageTools.EncodeWebpLossless(src), ImageFormat.Webp, "lossless WEBP"));
                else candidates.Add((ImageTools.Encode(src, ImageFormat.Jpeg, 95), ImageFormat.Jpeg, "JPEG at quality 95"));
                if (job.AllowWebp && fmt != ImageFormat.Webp && fmt != ImageFormat.Jpeg) candidates.Add((ImageTools.EncodeWebpLossless(src), ImageFormat.Webp, "lossless WEBP"));
            }
            else if (job.TargetKb > 0)
            {
                candidates.Add(ToTarget(src, fmt, job.TargetKb * 1024L, job.AllowWebp));
            }
            else
            {
                if (fmt == ImageFormat.Png) candidates.Add((PngOptimizer.Quantized(src, q), ImageFormat.Png, $"PNG with up to {PngOptimizer.ColorsFor(q)} colours"));
                else candidates.Add((ImageTools.Encode(src, fmt, q), fmt, $"quality {q}"));
                if (job.AllowWebp && fmt != ImageFormat.Webp) candidates.Add((ImageTools.Encode(src, ImageFormat.Webp, q), ImageFormat.Webp, $"WEBP quality {q}"));
            }
            var best = candidates.OrderBy(c => c.Data.Length).First();
            // never hand back a bigger file than the original (same size and format only)
            if (!scaled && best.Data.Length >= srcBytes && best.Fmt == srcFormat && original != null)
                return new ImageResult(original(), srcFormat, src.Width, src.Height, "_compressed", "already as small as it gets; kept the original");
            return new ImageResult(best.Data, best.Fmt, src.Width, src.Height, "_compressed", best.Note);
        }
        finally { if (scaled) src.Dispose(); }
    }

    /// <summary>Highest quality that fits under <paramref name="target"/> bytes (binary search), or the smallest possible.</summary>
    static (byte[], ImageFormat, string) ToTarget(SKBitmap src, ImageFormat fmt, long target, bool allowWebp)
    {
        var f = fmt == ImageFormat.Png && allowWebp ? ImageFormat.Webp : fmt;
        byte[] Enc(int q) => f == ImageFormat.Png ? PngOptimizer.Quantized(src, q) : ImageTools.Encode(src, f, q);
        int lo = 5, hi = 95; byte[]? best = null; var bestQ = lo;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            var d = Enc(mid);
            if (d.Length <= target) { best = d; bestQ = mid; lo = mid + 1; } else hi = mid - 1;
        }
        if (best != null) return (best, f, $"quality {bestQ} to fit {target / 1024} KB");
        var smallest = Enc(5);
        return (smallest, f, $"can't reach {target / 1024} KB at this size; smallest is quality 5 (try a smaller longest side)");
    }

    /// <summary>Writes a result beside the source ("photo_compressed.png", never overwriting) or into <paramref name="dir"/>.</summary>
    public static string Save(string source, ImageResult r, string? dir = null)
    {
        var baseName = dir == null ? source : Path.Combine(dir, Path.GetFileName(source));
        var outPath = ImageTools.UniqueOutput(baseName, r.Suffix, r.Extension);
        if (string.Equals(Path.GetFullPath(outPath), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
            outPath = ImageTools.UniqueOutput(baseName, "_converted", r.Extension);
        File.WriteAllBytes(outPath, r.Data);
        return outPath;
    }

    /// <summary>PNG bytes of any result (for the clipboard, which wants PNG).</summary>
    public static byte[] ToPng(ImageResult r)
    {
        if (r.Format == ImageFormat.Png) return r.Data;
        using var bmp = SKBitmap.Decode(r.Data) ?? throw new InvalidDataException("Could not read the result");
        return ImageTools.Encode(bmp, ImageFormat.Png, 100);
    }

    /// <summary>
    /// PDF with one page per image, in the given order. ImageSize: page = image (1 px = 1 pt).
    /// A4/Letter: each image fitted inside the margins, page turned to landscape for wide images. JPEGs are embedded as-is.
    /// </summary>
    public static string CombineToPdf(IReadOnlyList<string> paths, string outPath, PdfPageSize page = PdfPageSize.ImageSize, float marginPt = 0)
    {
        if (paths.Count == 0) throw new ArgumentException("No images");
        using (var stream = new SKFileWStream(outPath))
        using (var doc = SKDocument.CreatePdf(stream) ?? throw new InvalidOperationException("PDF support missing"))
        {
            foreach (var p in paths)
            {
                using var bmp = ImageTools.Load(p);
                // JPEGs go in as they are (much smaller PDFs) unless they need turning (EXIF orientation)
                SKImage? passthrough = null;
                if (ImageTools.FormatOf(p) == ImageFormat.Jpeg)
                {
                    using var codec = SKCodec.Create(p);
                    if (codec != null && codec.EncodedOrigin == SKEncodedOrigin.TopLeft) passthrough = SKImage.FromEncodedData(File.ReadAllBytes(p));
                }
                using var img = passthrough ?? SKImage.FromBitmap(bmp);
                float pw, ph;
                if (page == PdfPageSize.ImageSize) { pw = bmp.Width + 2 * marginPt; ph = bmp.Height + 2 * marginPt; }
                else
                {
                    (pw, ph) = page == PdfPageSize.A4 ? (595.28f, 841.89f) : (612f, 792f);
                    if (bmp.Width > bmp.Height) (pw, ph) = (ph, pw);
                }
                var canvas = doc.BeginPage(pw, ph);
                var aw = pw - 2 * marginPt; var ah = ph - 2 * marginPt;
                var k = Math.Min(aw / bmp.Width, ah / bmp.Height);
                if (page == PdfPageSize.ImageSize) k = 1;
                var dw = bmp.Width * k; var dh = bmp.Height * k;
                var rect = SKRect.Create(marginPt + (aw - dw) / 2, marginPt + (ah - dh) / 2, dw, dh);
                using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
                canvas.DrawImage(img, rect, paint);
                doc.EndPage();
            }
            doc.Close();
        }
        return outPath;
    }
}
