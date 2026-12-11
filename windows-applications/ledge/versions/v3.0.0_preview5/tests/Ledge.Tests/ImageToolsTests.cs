using Ledge.Core;
using SkiaSharp;

namespace Ledge.Tests;

public class ImageToolsTests : TempDirTest
{
    [Theory]
    [InlineData(200, 100, null, null, 50.0, true, 100, 50)]
    [InlineData(200, 100, null, null, 150.0, true, 300, 150)]
    [InlineData(10, 10, null, null, 1.0, true, 1, 1)]
    [InlineData(200, 100, 100, null, null, true, 100, 50)]
    [InlineData(200, 100, null, 50, null, true, 100, 50)]
    [InlineData(200, 100, 50, 50, null, true, 50, 25)]
    [InlineData(200, 100, 50, 50, null, false, 50, 50)]
    [InlineData(200, 100, 50, null, null, false, 50, 100)]
    [InlineData(200, 100, null, 30, null, false, 200, 30)]
    [InlineData(200, 100, null, null, null, true, 200, 100)]
    [InlineData(300, 200, 100, null, null, true, 100, 67)]
    public void TargetSize(int w, int h, int? nw, int? nh, double? pct, bool keep, int ew, int eh) =>
        Assert.Equal((ew, eh), ImageTools.TargetSize(w, h, nw, nh, pct, keep));

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(1001.0)]
    public void TargetSize_BadPercent_Throws(double pct) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageTools.TargetSize(10, 10, null, null, pct, true));

    [Fact]
    public void Resize_ByPercent()
    {
        var src = Img.Make(P("a.png"), 200, 100);
        var o = ImageTools.Resize(src, null, null, 50);
        Assert.Equal(P("a_resized.png"), o);
        Assert.Equal((100, 50), Img.Dimensions(o));
    }

    [Fact]
    public void Resize_ByWidth_KeepsAspect()
    {
        var src = Img.Make(P("a.png"), 200, 100);
        Assert.Equal((80, 40), Img.Dimensions(ImageTools.Resize(src, 80, null, null)));
    }

    [Fact]
    public void Resize_ByHeight_NoAspect()
    {
        var src = Img.Make(P("a.png"), 200, 100);
        Assert.Equal((200, 20), Img.Dimensions(ImageTools.Resize(src, null, 20, null, keepAspect: false)));
    }

    [Fact]
    public void Resize_KeepsFormat_Jpeg()
    {
        var src = Img.Make(P("a.jpg"), 100, 100);
        var o = ImageTools.Resize(src, 50, null, null);
        Assert.EndsWith("a_resized.jpg", o);
        using var codec = SKCodec.Create(o);
        Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
    }

    [Fact]
    public void Resize_NeverOverwrites()
    {
        var src = Img.Make(P("a.png"), 100, 100);
        var o1 = ImageTools.Resize(src, 50, null, null);
        var o2 = ImageTools.Resize(src, 40, null, null);
        var o3 = ImageTools.Resize(src, 30, null, null);
        Assert.Equal(P("a_resized.png"), o1);
        Assert.Equal(P("a_resized_2.png"), o2);
        Assert.Equal(P("a_resized_3.png"), o3);
        Assert.Equal((50, 50), Img.Dimensions(o1));
        Assert.Equal((40, 40), Img.Dimensions(o2));
    }

    [Fact]
    public void Resize_Bmp_StaysBmp()
    {
        var src = Img.Make(P("a.bmp"), 40, 20);
        var o = ImageTools.Resize(src, 20, null, null);
        Assert.EndsWith(".bmp", o);
        Assert.Equal((20, 10), Img.Dimensions(o));
    }

    [Theory]
    [InlineData(ImageFormat.Png, ".png")]
    [InlineData(ImageFormat.Jpeg, ".jpg")]
    [InlineData(ImageFormat.Webp, ".webp")]
    [InlineData(ImageFormat.Bmp, ".bmp")]
    public void ConvertTo_ProducesDecodableFile(ImageFormat fmt, string ext)
    {
        var src = Img.Make(P(fmt == ImageFormat.Png ? "src.jpg" : "src.png"), 64, 48);
        var o = ImageTools.ConvertTo(src, fmt);
        Assert.Equal(".", o.Substring(o.LastIndexOf('.'), 1));
        Assert.EndsWith(ext, o);
        Assert.Equal((64, 48), Img.Dimensions(o));
        Assert.Equal(fmt, ImageTools.FormatOf(o));
    }

    [Fact]
    public void ConvertTo_Bmp_HasBmpHeader_AndPreservesColour()
    {
        var src = Img.Make(P("src.png"), 10, 10);
        var o = ImageTools.ConvertTo(src, ImageFormat.Bmp);
        var bytes = File.ReadAllBytes(o);
        Assert.Equal((byte)'B', bytes[0]); Assert.Equal((byte)'M', bytes[1]);
        Assert.Equal(54 + 10 * 10 * 4, bytes.Length);
        using var a = SKBitmap.Decode(src); using var b = SKBitmap.Decode(o);
        Assert.Equal(a.GetPixel(3, 4), b.GetPixel(3, 4));
        Assert.Equal(a.GetPixel(9, 9), b.GetPixel(9, 9));
    }

    [Fact]
    public void ConvertTo_SameFormat_DoesNotOverwriteSource()
    {
        var src = Img.Make(P("src.png"), 10, 10);
        var before = File.ReadAllBytes(src);
        var o = ImageTools.ConvertTo(src, ImageFormat.Png);
        Assert.Equal(P("src_2.png"), o);
        Assert.Equal(before, File.ReadAllBytes(src));
    }

    [Fact]
    public void ConvertTo_Jpeg_FlattensAlphaOnWhite()
    {
        var p = P("alpha.png");
        using (var bmp = new SKBitmap(8, 8, SKColorType.Rgba8888, SKAlphaType.Premul))
        {
            bmp.Erase(SKColors.Transparent);
            using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(p, data.ToArray());
        }
        using var jpg = SKBitmap.Decode(ImageTools.ConvertTo(p, ImageFormat.Jpeg));
        var px = jpg.GetPixel(4, 4);
        Assert.True(px.Red > 240 && px.Green > 240 && px.Blue > 240);
    }

    [Fact]
    public void Compress_Lossless_Png_NeverBigger()
    {
        var src = Img.Make(P("a.png"), 120, 120, noisy: true);
        var (path, before, after) = ImageTools.Compress(src);
        Assert.True(after <= before);
        Assert.Equal(after, new FileInfo(path).Length);
        Assert.EndsWith("a_compressed.png", path);
        Assert.Equal((120, 120), Img.Dimensions(path));
    }

    [Fact]
    public void Compress_Lossless_Jpeg_NeverBigger()
    {
        var src = Img.Make(P("a.jpg"), 120, 120, noisy: true);
        var (path, before, after) = ImageTools.Compress(src);
        Assert.True(after <= before);
        Assert.EndsWith(".jpg", path);
    }

    [Fact]
    public void Compress_Lossless_Webp_NeverBigger()
    {
        var src = Img.Make(P("a.webp"), 120, 120, noisy: true);
        var (path, before, after) = ImageTools.Compress(src);
        Assert.True(after <= before);
        Assert.EndsWith(".webp", path);
    }

    [Fact]
    public void Compress_Lossy_Jpeg_SmallerThanHighQualitySource()
    {
        var src = Img.Make(P("a.jpg"), 200, 200, noisy: true);
        var (path, before, after) = ImageTools.Compress(src, 20);
        Assert.True(after < before);
        Assert.EndsWith(".jpg", path);
        Assert.Equal((200, 200), Img.Dimensions(path));
    }

    [Fact]
    public void Compress_Lossy_Quality_Monotonic()
    {
        var src = Img.Make(P("a.jpg"), 200, 200, noisy: true);
        var (_, _, low) = ImageTools.Compress(src, 10);
        var (_, _, high) = ImageTools.Compress(src, 80);
        Assert.True(low < high);
    }

    [Fact]
    public void Compress_Lossy_Png_StaysPngWithPalette()
    {
        // PNG has no quality setting: lossy compression reduces the colours and keeps the PNG format
        var src = Img.Make(P("a.png"), 100, 100, noisy: true);
        var (path, before, after) = ImageTools.Compress(src, 50);
        Assert.EndsWith("a_compressed.png", path);
        Assert.Equal((100, 100), Img.Dimensions(path));
        Assert.True(after < before, $"{after} >= {before}");
    }

    [Fact]
    public void Compress_Bmp_BecomesPng()
    {
        var src = Img.Make(P("a.bmp"), 50, 50);
        var (path, before, after) = ImageTools.Compress(src);
        Assert.EndsWith(".png", path);
        Assert.True(after < before);
    }

    [Fact]
    public void Compress_DoesNotOverwrite()
    {
        var src = Img.Make(P("a.png"), 50, 50);
        var r1 = ImageTools.Compress(src);
        var r2 = ImageTools.Compress(src);
        Assert.NotEqual(r1.Path, r2.Path);
        Assert.EndsWith("a_compressed_2.png", r2.Path);
    }

    [Fact]
    public void UniqueOutput_CountsUp()
    {
        var src = P("pic.png");
        File.WriteAllBytes(src, new byte[1]);
        Assert.Equal(P("pic_x.png"), ImageTools.UniqueOutput(src, "_x", ".png"));
        File.WriteAllBytes(P("pic_x.png"), new byte[1]);
        Assert.Equal(P("pic_x_2.png"), ImageTools.UniqueOutput(src, "_x", ".png"));
        File.WriteAllBytes(P("pic_x_2.png"), new byte[1]);
        Assert.Equal(P("pic_x_3.png"), ImageTools.UniqueOutput(src, "_x", ".png"));
    }

    [Fact]
    public void CombineToPdf_CreatesPdf_InNaturalOrder()
    {
        var a = Img.Make(P("img10.png"), 30, 20);
        var b = Img.Make(P("img2.png"), 30, 20);
        var o = ImageTools.CombineToPdf(new[] { a, b });
        Assert.Equal(P("img2_combined.pdf"), o);
        var bytes = File.ReadAllBytes(o);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 200);
    }

    [Fact]
    public void CombineToPdf_ExplicitOutput_AndEmptyThrows()
    {
        var a = Img.Make(P("a.jpg"), 30, 20);
        var o = ImageTools.CombineToPdf(new[] { a }, P("out.pdf"));
        Assert.Equal(P("out.pdf"), o);
        Assert.StartsWith("%PDF", File.ReadAllText(o, System.Text.Encoding.Latin1).Substring(0, 5));
        Assert.Throws<ArgumentException>(() => ImageTools.CombineToPdf(Array.Empty<string>()));
    }

    [Fact]
    public void Size_ReadsDimensions_AndRejectsGarbage()
    {
        var a = Img.Make(P("a.png"), 33, 17);
        Assert.Equal((33, 17), ImageTools.Size(a));
        var bad = P("bad.png");
        File.WriteAllText(bad, "not an image");
        Assert.Throws<InvalidDataException>(() => ImageTools.Size(bad));
        Assert.Throws<InvalidDataException>(() => ImageTools.Resize(bad, 10, null, null));
    }

    [Theory]
    [InlineData("a.PNG", true)]
    [InlineData("a.jpeg", true)]
    [InlineData("a.webp", true)]
    [InlineData("a.heic", true)]
    [InlineData("a.txt", false)]
    [InlineData("a", false)]
    public void IsImage(string name, bool expected) => Assert.Equal(expected, ImageTools.IsImage(name));

    [Theory]
    [InlineData("a.jpg", ImageFormat.Jpeg)]
    [InlineData("a.JPEG", ImageFormat.Jpeg)]
    [InlineData("a.webp", ImageFormat.Webp)]
    [InlineData("a.bmp", ImageFormat.Bmp)]
    [InlineData("a.gif", ImageFormat.Png)]
    [InlineData("a.png", ImageFormat.Png)]
    public void FormatOf(string name, ImageFormat f) => Assert.Equal(f, ImageTools.FormatOf(name));
}

public class NaturalComparerTests
{
    static string[] Sort(params string[] s) => s.OrderBy(x => x, NaturalComparer.Instance).ToArray();

    [Fact]
    public void NumbersCompareNumerically() =>
        Assert.Equal(new[] { "img1", "img2", "img10", "img100" }, Sort("img100", "img10", "img2", "img1"));

    [Fact]
    public void CaseInsensitive() => Assert.Equal(0, NaturalComparer.Instance.Compare("ABC", "abc"));

    [Fact]
    public void LeadingZerosIgnored() => Assert.Equal(0, NaturalComparer.Instance.Compare("a01", "a1"));

    [Fact]
    public void PrefixSortsFirst() => Assert.True(NaturalComparer.Instance.Compare("a", "a1") < 0);

    [Fact]
    public void MultipleNumberGroups() =>
        Assert.Equal(new[] { "v1.2", "v1.10", "v2.1" }, Sort("v2.1", "v1.10", "v1.2"));

    [Fact]
    public void Nulls()
    {
        Assert.Equal(0, NaturalComparer.Instance.Compare(null, null));
        Assert.True(NaturalComparer.Instance.Compare(null, "a") < 0);
    }
}
