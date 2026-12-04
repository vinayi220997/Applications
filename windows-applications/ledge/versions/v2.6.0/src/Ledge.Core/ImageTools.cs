using SkiaSharp;

namespace Ledge.Core;

public enum ImageFormat { Png, Jpeg, Webp, Bmp }

/// <summary>Resize, convert, compress and combine images. Never overwrites: outputs get a suffix and a counter.</summary>
public static class ImageTools
{
    public static readonly string[] InputExtensions = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".ico", ".wbmp", ".heif", ".heic", ".avif" };

    public static bool IsImage(string path) => InputExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static string Extension(ImageFormat f) => f switch
    {
        ImageFormat.Png => ".png", ImageFormat.Jpeg => ".jpg", ImageFormat.Webp => ".webp", ImageFormat.Bmp => ".bmp", _ => ".png",
    };

    public static ImageFormat FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => ImageFormat.Jpeg, ".webp" => ImageFormat.Webp, ".bmp" => ImageFormat.Bmp, _ => ImageFormat.Png,
    };

    /// <summary>"photo.png" + "_resized" → "photo_resized.png", or "photo_resized_2.png" if taken.</summary>
    public static string UniqueOutput(string source, string suffix, string ext)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(source))!;
        var name = Path.GetFileNameWithoutExtension(source);
        var candidate = Path.Combine(dir, name + suffix + ext);
        for (var n = 2; File.Exists(candidate); n++) candidate = Path.Combine(dir, $"{name}{suffix}_{n}{ext}");
        return candidate;
    }

    public static (int Width, int Height) Size(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException("Unsupported or damaged image: " + Path.GetFileName(path));
        return (codec.Info.Width, codec.Info.Height);
    }

    public static SKBitmap Load(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException("Unsupported or damaged image: " + Path.GetFileName(path));
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var bmp = new SKBitmap(info);
        var r = codec.GetPixels(info, bmp.GetPixels());
        if (r is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) { bmp.Dispose(); throw new InvalidDataException($"Could not decode {Path.GetFileName(path)}: {r}"); }
        return ApplyOrientation(bmp, codec.EncodedOrigin);
    }

    static SKBitmap ApplyOrientation(SKBitmap bmp, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft) return bmp;
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var outBmp = new SKBitmap(swap ? bmp.Height : bmp.Width, swap ? bmp.Width : bmp.Height, bmp.ColorType, bmp.AlphaType);
        using (var c = new SKCanvas(outBmp))
        {
            float w = bmp.Width, h = bmp.Height;
            var m = origin switch
            {
                SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
                SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
                _ => SKMatrix.Identity,
            };
            c.SetMatrix(m);
            c.DrawBitmap(bmp, 0, 0);
        }
        bmp.Dispose();
        return outBmp;
    }

    public static byte[] Encode(SKBitmap bmp, ImageFormat fmt, int quality)
    {
        if (fmt == ImageFormat.Bmp) return EncodeBmp(bmp);
        using var img = SKImage.FromBitmap(bmp);
        var skFmt = fmt switch { ImageFormat.Jpeg => SKEncodedImageFormat.Jpeg, ImageFormat.Webp => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png };
        if (fmt == ImageFormat.Jpeg)
        {
            // JPEG has no alpha: flatten onto white.
            using var flat = new SKBitmap(bmp.Width, bmp.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
            using (var c = new SKCanvas(flat)) { c.Clear(SKColors.White); c.DrawBitmap(bmp, 0, 0); }
            using var fi = SKImage.FromBitmap(flat);
            using var d = fi.Encode(skFmt, quality);
            return d.ToArray();
        }
        using var data = img.Encode(skFmt, quality) ?? throw new InvalidOperationException("Encoding failed for " + fmt);
        return data.ToArray();
    }

    /// <summary>32-bit BI_RGB bottom-up BMP (Skia has no BMP encoder).</summary>
    static byte[] EncodeBmp(SKBitmap src)
    {
        using var bmp = src.Copy(SKColorType.Bgra8888);
        int w = bmp.Width, h = bmp.Height, stride = w * 4, size = 54 + stride * h;
        var buf = new byte[size];
        using var ms = new MemoryStream(buf);
        using var bw = new BinaryWriter(ms);
        bw.Write((byte)'B'); bw.Write((byte)'M'); bw.Write(size); bw.Write(0); bw.Write(54);
        bw.Write(40); bw.Write(w); bw.Write(h); bw.Write((short)1); bw.Write((short)32); bw.Write(0); bw.Write(stride * h); bw.Write(2835); bw.Write(2835); bw.Write(0); bw.Write(0);
        var pixels = bmp.Bytes;
        for (var y = h - 1; y >= 0; y--) bw.Write(pixels, y * bmp.RowBytes, stride);
        return buf;
    }

    public static (int W, int H) TargetSize(int w, int h, int? newW, int? newH, double? percent, bool keepAspect)
    {
        if (percent is { } p)
        {
            if (p <= 0 || p > 1000) throw new ArgumentOutOfRangeException(nameof(percent));
            return (Math.Max(1, (int)Math.Round(w * p / 100)), Math.Max(1, (int)Math.Round(h * p / 100)));
        }
        if (newW is null && newH is null) return (w, h);
        if (keepAspect)
        {
            if (newW is { } nw && newH is null) return (nw, Math.Max(1, (int)Math.Round(h * (double)nw / w)));
            if (newH is { } nh && newW is null) return (Math.Max(1, (int)Math.Round(w * (double)nh / h)), nh);
            var scale = Math.Min(newW!.Value / (double)w, newH!.Value / (double)h);
            return (Math.Max(1, (int)Math.Round(w * scale)), Math.Max(1, (int)Math.Round(h * scale)));
        }
        return (newW ?? w, newH ?? h);
    }

    public static string Resize(string path, int? width, int? height, double? percent, bool keepAspect = true)
    {
        var job = percent is { } p ? new ImageJob { Op = ImageOp.Resize, ByPercent = true, Percent = p }
                                   : new ImageJob { Op = ImageOp.Resize, ByPercent = false, Width = width, Height = height, KeepAspect = keepAspect };
        return ImageJobs.Save(path, ImageJobs.Run(path, job));
    }

    public static string ConvertTo(string path, ImageFormat fmt, int quality = 92)
        => ImageJobs.Save(path, ImageJobs.Run(path, new ImageJob { Op = ImageOp.Convert, Format = fmt, Quality = quality }));

    /// <summary>Compression (quality 100 = lossless). Never makes a file bigger.</summary>
    public static (string Path, long Before, long After) Compress(string path, int quality = 100)
    {
        var before = new FileInfo(path).Length;
        var job = quality >= 100 ? new ImageJob { Level = CompressLevel.Lossless } : new ImageJob { Level = CompressLevel.Custom, CustomQuality = quality };
        var r = ImageJobs.Run(path, job);
        return (ImageJobs.Save(path, r), before, r.Data.Length);
    }

    public static byte[] EncodeWebpLossless(SKBitmap bmp)
    {
        using var pix = bmp.PeekPixels();
        using var data = pix.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 100));
        return data.ToArray();
    }

    /// <summary>One PDF page per image (name order), each page the size of its image.</summary>
    public static string CombineToPdf(IEnumerable<string> paths, string? outPath = null)
    {
        var list = paths.OrderBy(p => p, NaturalComparer.Instance).ToList();
        if (list.Count == 0) throw new ArgumentException("No images");
        return ImageJobs.CombineToPdf(list, outPath ?? UniqueOutput(list[0], "_combined", ".pdf"));
    }
}

/// <summary>Sorts "img2" before "img10".</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();
    public int Compare(string? a, string? b)
    {
        if (a == null || b == null) return string.Compare(a, b, StringComparison.Ordinal);
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                var na = a[si..i].TrimStart('0'); var nb = b[sj..j].TrimStart('0');
                if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                var c = string.CompareOrdinal(na, nb);
                if (c != 0) return c;
            }
            else
            {
                var c = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }
}
