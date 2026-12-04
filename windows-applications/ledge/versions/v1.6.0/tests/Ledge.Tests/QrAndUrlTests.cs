using System.Net;
using Ledge.Core;
using SkiaSharp;

namespace Ledge.Tests;

public class QrToolsTests : TempDirTest
{
    [Fact]
    public void Png_HasPngSignature()
    {
        var png = QrTools.Png("hello");
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());
    }

    [Fact]
    public void Png_DecodesToSquareMultipleOfModuleSize()
    {
        using var bmp = SKBitmap.Decode(QrTools.Png("hello", 10));
        Assert.Equal(bmp.Width, bmp.Height);
        Assert.Equal(0, bmp.Width % 10);
        Assert.True(bmp.Width >= 21 * 10);
    }

    [Fact]
    public void Png_LargerModuleSize_LargerImage()
    {
        using var a = SKBitmap.Decode(QrTools.Png("hello", 5));
        using var b = SKBitmap.Decode(QrTools.Png("hello", 20));
        Assert.Equal(a.Width * 4, b.Width);
    }

    [Fact]
    public void Png_LongerText_LargerImage()
    {
        using var a = SKBitmap.Decode(QrTools.Png("hi", 4));
        using var b = SKBitmap.Decode(QrTools.Png(new string('x', 300), 4));
        Assert.True(b.Width > a.Width);
    }

    [Fact]
    public void Png_QuietZoneColour_FollowsDarkFlag()
    {
        using var light = SKBitmap.Decode(QrTools.Png("hello", 10, dark: false));
        using var dark = SKBitmap.Decode(QrTools.Png("hello", 10, dark: true));
        Assert.Equal(SKColors.White, light.GetPixel(0, 0).WithAlpha(255));
        Assert.Equal(SKColors.Black, dark.GetPixel(0, 0).WithAlpha(255));
    }

    [Fact]
    public void Svg_IsSvgMarkup()
    {
        var svg = QrTools.Svg("hello");
        Assert.Contains("<svg", svg);
        Assert.Contains("</svg>", svg);
    }

    [Fact]
    public void Save_Png()
    {
        var p = P("q.png");
        QrTools.Save("hello", p);
        Assert.Equal(QrTools.Png("hello"), File.ReadAllBytes(p));
    }

    [Fact]
    public void Save_Png_UppercaseExtension()
    {
        var p = P("q.PNG");
        QrTools.Save("hello", p);
        Assert.Equal(0x89, File.ReadAllBytes(p)[0]);
    }

    [Theory]
    [InlineData("q.jpg", SKEncodedImageFormat.Jpeg)]
    [InlineData("q.jpeg", SKEncodedImageFormat.Jpeg)]
    [InlineData("q.webp", SKEncodedImageFormat.Webp)]
    public void Save_Lossy_DecodesToSameSizeAsPng(string name, SKEncodedImageFormat fmt)
    {
        var p = P(name);
        QrTools.Save("hello", p);
        using var codec = SKCodec.Create(p);
        Assert.Equal(fmt, codec.EncodedFormat);
        using var png = SKBitmap.Decode(QrTools.Png("hello"));
        Assert.Equal(png.Width, codec.Info.Width);
        Assert.Equal(png.Height, codec.Info.Height);
    }

    [Fact]
    public void Save_Svg()
    {
        var p = P("q.svg");
        QrTools.Save("hello", p);
        Assert.Contains("<svg", File.ReadAllText(p));
    }

    [Fact]
    public void Save_UnsupportedExtension_Throws() =>
        Assert.Throws<NotSupportedException>(() => QrTools.Save("hello", P("q.gif")));
}

public class UrlShortenerTests
{
    [Fact]
    public async Task Success_ReturnsShortUrl_AndEscapesArgument()
    {
        var h = new FakeHandler(_ => FakeHandler.Text("https://is.gd/abc123\n"));
        var s = new UrlShortener(new HttpClient(h));
        var r = await s.ShortenAsync("https://example.com/a b?x=1&y=2".Replace(" ", "%20"));
        Assert.Equal("https://is.gd/abc123", r);
        var uri = h.Requests[0].RequestUri!.ToString();
        Assert.StartsWith("https://is.gd/create.php?format=simple&url=", uri);
        Assert.Contains("%3A%2F%2Fexample.com", uri);
        Assert.Contains("%26y%3D2", uri);
    }

    [Fact]
    public async Task ErrorBody_WithOkStatus_Throws()
    {
        var h = new FakeHandler(_ => FakeHandler.Text("Error: Please enter a valid URL to shorten"));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new UrlShortener(new HttpClient(h)).ShortenAsync("https://example.com"));
        Assert.Contains("Please enter a valid URL", ex.Message);
    }

    [Fact]
    public async Task ErrorStatus_Throws()
    {
        var h = new FakeHandler(_ => FakeHandler.Text("https://is.gd/x", HttpStatusCode.BadRequest));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new UrlShortener(new HttpClient(h)).ShortenAsync("https://example.com"));
    }

    [Fact]
    public async Task LongErrorBody_IsTruncated()
    {
        var h = new FakeHandler(_ => FakeHandler.Text(new string('e', 1000)));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new UrlShortener(new HttpClient(h)).ShortenAsync("https://example.com"));
        Assert.True(ex.Message.Length < 260);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("example.com")]
    [InlineData("ftp://example.com")]
    [InlineData("")]
    public async Task NonUrl_ThrowsArgumentException_WithoutRequest(string arg)
    {
        var h = new FakeHandler(_ => FakeHandler.Text("https://is.gd/x"));
        await Assert.ThrowsAsync<ArgumentException>(() => new UrlShortener(new HttpClient(h)).ShortenAsync(arg));
        Assert.Empty(h.Requests);
    }
}

public class BrowsersTests
{
    [Theory]
    [InlineData("chrome.exe", "Google Chrome")]
    [InlineData("msedge.exe", "Microsoft Edge")]
    [InlineData("/opt/apps/Firefox.EXE", "Mozilla Firefox")]
    [InlineData("/usr/lib/brave.exe", "Brave")]
    [InlineData("zen.exe", "Zen")]
    public void FromProcess_Known(string exe, string name) => Assert.Equal(name, Browsers.FromProcess(exe)!.Name);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("notepad.exe")]
    [InlineData("chrome")]
    public void FromProcess_Unknown(string? exe) => Assert.Null(Browsers.FromProcess(exe));

    [Fact]
    public void Known_ExeNamesUnique() =>
        Assert.Equal(Browsers.Known.Count, Browsers.Known.Select(b => b.ExeName).Distinct().Count());
}
