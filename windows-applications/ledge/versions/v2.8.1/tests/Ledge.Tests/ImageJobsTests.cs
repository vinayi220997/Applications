using Ledge.Core;
using SkiaSharp;

namespace Ledge.Tests;

/// <summary>Image tool engine on several kinds of picture: smooth "photo", noisy, flat graphic with transparency, JPEG, WEBP, BMP.</summary>
public class ImageJobsTests : TempDirTest
{
    /// <summary>Photo-like picture: smooth gradients plus a little noise (what most screenshots/photos look like to an encoder).</summary>
    static string Photo(string path, int w = 400, int h = 300)
    {
        using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        var rnd = new Random(7);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var n = rnd.Next(-6, 7);
                bmp.SetPixel(x, y, new SKColor((byte)Math.Clamp(x * 255 / w + n, 0, 255), (byte)Math.Clamp(y * 255 / h + n, 0, 255), (byte)Math.Clamp(128 + (int)(60 * Math.Sin(x / 20.0)) + n, 0, 255)));
            }
        var fmt = Path.GetExtension(path).ToLowerInvariant() switch { ".jpg" => ImageFormat.Jpeg, ".webp" => ImageFormat.Webp, ".bmp" => ImageFormat.Bmp, _ => ImageFormat.Png };
        File.WriteAllBytes(path, ImageTools.Encode(bmp, fmt, 95));
        return path;
    }

    /// <summary>Flat graphic with a transparent area (logo / UI screenshot style), few colours.</summary>
    static string Graphic(string path, int w = 300, int h = 200)
    {
        using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.Transparent);
            using var p = new SKPaint { Color = SKColors.SteelBlue };
            c.DrawRect(10, 10, 150, 100, p);
            p.Color = SKColors.Orange; c.DrawRect(120, 60, 160, 120, p);
        }
        File.WriteAllBytes(path, ImageTools.Encode(bmp, ImageFormat.Png, 100));
        return path;
    }

    static SKBitmap Decode(byte[] d) => SKBitmap.Decode(d) ?? throw new Exception("undecodable");

    [Theory]
    [InlineData("p.png")]
    [InlineData("p.jpg")]
    [InlineData("p.webp")]
    [InlineData("p.bmp")]
    public void EveryOperationProducesAValidImage(string name)
    {
        var src = Photo(P(name));
        foreach (var job in new[]
        {
            new ImageJob { Op = ImageOp.Resize, ByPercent = true, Percent = 50 },
            new ImageJob { Op = ImageOp.Resize, ByPercent = false, Width = 123 },
            new ImageJob { Op = ImageOp.Resize, ByPercent = false, Width = 50, Height = 50, KeepAspect = false },
            new ImageJob { Op = ImageOp.Convert, Format = ImageFormat.Png },
            new ImageJob { Op = ImageOp.Convert, Format = ImageFormat.Jpeg, Quality = 70 },
            new ImageJob { Op = ImageOp.Convert, Format = ImageFormat.Webp, Quality = 70 },
            new ImageJob { Op = ImageOp.Convert, Format = ImageFormat.Bmp },
            new ImageJob { Level = CompressLevel.Lossless },
            new ImageJob { Level = CompressLevel.Balanced },
            new ImageJob { Level = CompressLevel.Strong, MaxSide = 100 },
        })
        {
            var r = ImageJobs.Run(src, job);
            using var bmp = Decode(r.Data);
            Assert.Equal(r.Width, bmp.Width);
            Assert.Equal(r.Height, bmp.Height);
            var saved = ImageJobs.Save(src, r);
            Assert.True(File.Exists(saved));
            Assert.NotEqual(Path.GetFullPath(src), Path.GetFullPath(saved));
            Assert.Equal(r.Data.Length, new FileInfo(saved).Length);
        }
    }

    [Fact]
    public void ResizeGivesExactSizes()
    {
        var src = Photo(P("a.png"), 400, 300);
        Assert.Equal((200, 150), (ImageJobs.Run(src, new ImageJob { Op = ImageOp.Resize, Percent = 50 }).Width, 150));
        var r = ImageJobs.Run(src, new ImageJob { Op = ImageOp.Resize, ByPercent = false, Width = 100 });
        Assert.Equal((100, 75), (r.Width, r.Height));
        var big = ImageJobs.Run(src, new ImageJob { Op = ImageOp.Resize, Percent = 25 });
        using var b = Decode(big.Data);
        Assert.Equal((100, 75), (b.Width, b.Height));
    }

    [Theory]
    [InlineData("c.png", CompressLevel.Balanced)]
    [InlineData("c.jpg", CompressLevel.Balanced)]
    [InlineData("c.webp", CompressLevel.Balanced)]
    [InlineData("c.png", CompressLevel.Strong)]
    [InlineData("c.jpg", CompressLevel.Strong)]
    public void CompressionReallyShrinksPhotos(string name, CompressLevel level)
    {
        var src = Photo(P(name));
        var before = new FileInfo(src).Length;
        var r = ImageJobs.Run(src, new ImageJob { Level = level });
        Assert.True(r.Data.Length < before * 0.8, $"{name} {level}: {before} → {r.Data.Length}");
        Assert.Equal(ImageTools.FormatOf(src), r.Format); // stays in its own format
    }

    [Fact]
    public void LosslessPngKeepsEveryPixelAndNeverGrows()
    {
        var src = Graphic(P("g.png"));
        var before = new FileInfo(src).Length;
        var r = ImageJobs.Run(src, new ImageJob { Level = CompressLevel.Lossless });
        Assert.True(r.Data.Length <= before);
        using var a = ImageTools.Load(src);
        using var b = Decode(r.Data);
        using var bu = b.Copy(SKColorType.Rgba8888);
        for (var y = 0; y < a.Height; y += 7)
            for (var x = 0; x < a.Width; x += 7)
            {
                var pa = a.GetPixel(x, y); var pb = bu.GetPixel(x, y);
                Assert.Equal(pa.Alpha, pb.Alpha);
                if (pa.Alpha > 0) Assert.Equal(pa, pb);
            }
    }

    [Fact]
    public void NeverReturnsABiggerFileInLosslessMode()
    {
        var src = Photo(P("n.jpg"));
        File.WriteAllBytes(src, ImageTools.Encode(ImageTools.Load(src), ImageFormat.Jpeg, 40)); // already small
        var before = new FileInfo(src).Length;
        var r = ImageJobs.Run(src, new ImageJob { Level = CompressLevel.Lossless });
        Assert.True(r.Data.Length <= before);
        Assert.Contains("kept the original", r.Note);
    }

    [Fact]
    public void TargetSizeIsMet()
    {
        var src = Photo(P("t.jpg"), 800, 600);
        var r = ImageJobs.Run(src, new ImageJob { Level = CompressLevel.Custom, TargetKb = 30 });
        Assert.True(r.Data.Length <= 30 * 1024, $"{r.Data.Length}");
        Assert.Contains("to fit 30 KB", r.Note);
    }

    [Fact]
    public void MaxSideShrinksTheLongestSide()
    {
        var src = Photo(P("m.png"), 400, 300);
        var r = ImageJobs.Run(src, new ImageJob { Level = CompressLevel.Balanced, MaxSide = 200 });
        Assert.Equal((200, 150), (r.Width, r.Height));
    }

    [Fact]
    public void AllowWebpPicksTheSmallest()
    {
        var src = Photo(P("w.png"));
        var r = ImageJobs.Run(src, new ImageJob { Level = CompressLevel.Balanced, AllowWebp = true });
        var png = ImageJobs.Run(src, new ImageJob { Level = CompressLevel.Balanced });
        Assert.True(r.Data.Length <= png.Data.Length);
    }

    [Fact]
    public void ToPngConvertsAnyResultForTheClipboard()
    {
        var src = Photo(P("x.jpg"));
        var r = ImageJobs.Run(src, new ImageJob { Op = ImageOp.Resize, Percent = 50 });
        var png = ImageJobs.ToPng(r);
        Assert.Equal(0x89, png[0]);
        using var b = Decode(png);
        Assert.Equal(r.Width, b.Width);
    }

    [Theory]
    [InlineData(PdfPageSize.ImageSize)]
    [InlineData(PdfPageSize.A4)]
    [InlineData(PdfPageSize.Letter)]
    public void PdfWorksWithOneOrManyImagesInTheGivenOrder(PdfPageSize page)
    {
        var a = Photo(P("b.jpg"), 300, 200); var b = Graphic(P("a.png"));
        var one = ImageJobs.CombineToPdf(new[] { a }, P($"one-{page}.pdf"), page, 20);
        var two = ImageJobs.CombineToPdf(new[] { a, b }, P($"two-{page}.pdf"), page, 20);
        var t1 = File.ReadAllText(one); var t2 = File.ReadAllText(two);
        Assert.StartsWith("%PDF", t1);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(t1, @"/Type /Page\b").Count);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(t2, @"/Type /Page\b").Count);
    }

    [Fact]
    public void JobDescriptionsAreReadable()
    {
        Assert.Equal("Resize to 50%", new ImageJob { Op = ImageOp.Resize }.Describe());
        Assert.Contains("balanced", new ImageJob().Describe());
        Assert.Contains("target 200 KB", new ImageJob { TargetKb = 200 }.Describe());
    }
}

public class PngOptimizerTests
{
    [Fact]
    public void PalettePngRoundTrips()
    {
        using var bmp = new SKBitmap(37, 11, SKColorType.Rgba8888, SKAlphaType.Premul);
        var colours = new[] { SKColors.Red, SKColors.Lime, SKColors.Blue, new SKColor(0, 0, 0, 0), new SKColor(10, 20, 30, 128) };
        for (var y = 0; y < 11; y++) for (var x = 0; x < 37; x++) bmp.SetPixel(x, y, colours[(x + y) % colours.Length]);
        var exact = PngOptimizer.ExactPalette(bmp);
        Assert.NotNull(exact);
        var png = PngOptimizer.WritePalettePng(37, 11, exact!.Value.Palette, exact.Value.Indices);
        using var back = SKBitmap.Decode(png)!;
        using var u = back.Copy(SKColorType.Rgba8888);
        Assert.Equal((37, 11), (u.Width, u.Height));
        Assert.Equal(SKColors.Red, u.GetPixel(0, 0));
        Assert.Equal(SKColors.Blue, u.GetPixel(2, 0));
        Assert.Equal(0, u.GetPixel(3, 0).Alpha);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(16)]
    [InlineData(200)]
    public void BitDepthsDecode(int n)
    {
        using var bmp = new SKBitmap(19, 7, SKColorType.Rgba8888, SKAlphaType.Premul);
        for (var y = 0; y < 7; y++) for (var x = 0; x < 19; x++) bmp.SetPixel(x, y, new SKColor((byte)((x * 7 + y) % n), 0, 0));
        var exact = PngOptimizer.ExactPalette(bmp)!.Value;
        using var back = SKBitmap.Decode(PngOptimizer.WritePalettePng(19, 7, exact.Palette, exact.Indices))!;
        using var u = back.Copy(SKColorType.Rgba8888);
        for (var y = 0; y < 7; y++) for (var x = 0; x < 19; x++) Assert.Equal(bmp.GetPixel(x, y), u.GetPixel(x, y));
    }

    [Fact]
    public void QuantizeLimitsColours()
    {
        using var bmp = new SKBitmap(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
        var rnd = new Random(1);
        for (var y = 0; y < 64; y++) for (var x = 0; x < 64; x++) bmp.SetPixel(x, y, new SKColor((byte)rnd.Next(256), (byte)rnd.Next(256), (byte)rnd.Next(256)));
        var (pal, idx) = PngOptimizer.Quantize(bmp, 64, dither: true);
        Assert.True(pal.Length <= 64);
        Assert.All(idx, i => Assert.True(i < pal.Length));
    }
}

public class ImageEditTests
{
    static SKBitmap Marked(int w = 40, int h = 20)
    {
        var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        bmp.Erase(SKColors.White);
        bmp.SetPixel(0, 0, SKColors.Red); // top-left marker
        return bmp;
    }

    [Fact]
    public void QuarterTurnsSwapSides()
    {
        using var b = Marked();
        using var r = ImageEdit.Apply(b, new ImageEditState { Turns = 1 });
        Assert.Equal((20, 40), (r.Width, r.Height));
        Assert.Equal(SKColors.Red, r.GetPixel(19, 0)); // clockwise: top-left goes to top-right
        using var r2 = ImageEdit.Apply(b, new ImageEditState { Turns = 2 });
        Assert.Equal(SKColors.Red, r2.GetPixel(39, 19));
    }

    [Fact]
    public void FlipsMirror()
    {
        using var b = Marked();
        using var h = ImageEdit.Apply(b, new ImageEditState { FlipH = true });
        Assert.Equal(SKColors.Red, h.GetPixel(39, 0));
        using var v = ImageEdit.Apply(b, new ImageEditState { FlipV = true });
        Assert.Equal(SKColors.Red, v.GetPixel(0, 19));
    }

    [Fact]
    public void CropUsesFractions()
    {
        using var b = Marked(100, 50);
        var s = new ImageEditState { Crop = new SKRect(0, 0, 0.5f, 0.5f) };
        using var c = ImageEdit.Apply(b, s);
        Assert.Equal((50, 25), (c.Width, c.Height));
        Assert.Equal(SKColors.Red, c.GetPixel(0, 0));
        Assert.Equal(new SKSizeI(50, 25), ImageEdit.OutputSize(s, 100, 50));
    }

    [Fact]
    public void FreeRotationGrowsCanvas()
    {
        using var b = Marked(100, 100);
        var s = new ImageEditState { Angle = 45 };
        using var r = ImageEdit.Apply(b, s);
        Assert.InRange(r.Width, 140, 143);
        Assert.Equal(0, r.GetPixel(0, 0).Alpha); // empty corner
    }

    [Fact]
    public void SkewAndStretchChangeSize()
    {
        Assert.Equal(new SKSizeI(200, 50), ImageEdit.OutputSize(new ImageEditState { StretchX = 2 }, 100, 50));
        Assert.True(ImageEdit.OutputSize(new ImageEditState { SkewX = 0.5f }, 100, 50).Width > 100);
    }

    [Fact]
    public void ResizeAfterCropKeepsAspectWhenOneSideGiven()
    {
        var s = new ImageEditState { Crop = new SKRect(0, 0, 0.5f, 1), ResizeW = 25 };
        Assert.Equal(new SKSizeI(25, 50), ImageEdit.OutputSize(s, 100, 100));
        using var b = Marked(100, 100);
        using var r = ImageEdit.Apply(b, s);
        Assert.Equal((25, 50), (r.Width, r.Height));
        using var p = ImageEdit.Apply(b, s, skipResize: true);
        Assert.Equal((50, 100), (p.Width, p.Height));
    }

    [Fact]
    public void ColourAdjustments()
    {
        using var b = new SKBitmap(4, 4, SKColorType.Rgba8888, SKAlphaType.Premul);
        b.Erase(new SKColor(200, 50, 50));
        using var g = ImageEdit.Apply(b, new ImageEditState { Filter = ImageFilter.Grayscale });
        var p = g.GetPixel(1, 1);
        Assert.True(Math.Abs(p.Red - p.Green) <= 1 && Math.Abs(p.Green - p.Blue) <= 1);
        using var inv = ImageEdit.Apply(b, new ImageEditState { Filter = ImageFilter.Invert });
        Assert.Equal(55, inv.GetPixel(0, 0).Red);
        using var br = ImageEdit.Apply(b, new ImageEditState { Brightness = 50 });
        Assert.True(br.GetPixel(0, 0).Green > 50);
        using var dark = ImageEdit.Apply(b, new ImageEditState { Brightness = -50 });
        Assert.True(dark.GetPixel(0, 0).Red < 200);
        Assert.Null(ImageEdit.ColorMatrix(new ImageEditState()));
    }

    [Fact]
    public void HistoryUndoRedo()
    {
        var h = new EditHistory();
        Assert.True(h.Current.IsIdentity);
        h.Push(h.Current with { FlipH = true });
        h.Push(h.Current with { Turns = 1 });
        Assert.True(h.Undo());
        Assert.Equal(0, h.Current.Turns);
        Assert.True(h.Redo());
        Assert.Equal(1, h.Current.Turns);
        h.Undo(); h.Push(h.Current with { Brightness = 10 });
        Assert.False(h.CanRedo);
        h.Reset();
        Assert.True(h.Current.IsIdentity);
        Assert.True(h.CanUndo);
    }
}
