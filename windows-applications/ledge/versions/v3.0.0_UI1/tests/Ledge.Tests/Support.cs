using SkiaSharp;
using Ledge.Core;

namespace Ledge.Tests;

public abstract class TempDirTest : IDisposable
{
    public string Dir { get; }
    protected TempDirTest()
    {
        Dir = Path.Combine(Path.GetTempPath(), "ledge-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Dir);
    }
    protected string P(string name) => Path.Combine(Dir, name);
    public void Dispose() { try { Directory.Delete(Dir, true); } catch { } }
}

public sealed class FakeClock : IClock
{
    public DateTime Now { get; set; } = new DateTime(2026, 1, 1, 12, 0, 0);
    public void Advance(TimeSpan t) => Now += t;
    public void AdvanceMinutes(double m) => Now += TimeSpan.FromMinutes(m);
}

public sealed class FakeHandler : HttpMessageHandler
{
    readonly Func<HttpRequestMessage, string?, HttpResponseMessage> _respond;
    public List<HttpRequestMessage> Requests { get; } = new();
    public List<string?> Bodies { get; } = new();
    public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = (r, _) => respond(r);
    public FakeHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> respond) => _respond = respond;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
        lock (Requests) { Requests.Add(request); Bodies.Add(body); }
        return _respond(request, body);
    }

    public static HttpResponseMessage Text(string s, System.Net.HttpStatusCode code = System.Net.HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(s) };
}

public static class Img
{
    /// <summary>Creates a noisy RGB image (deterministic) so that lossy/lossless sizes behave realistically.</summary>
    public static string Make(string path, int w, int h, bool noisy = false)
    {
        using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        var rnd = new Random(42);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var c = noisy
                    ? new SKColor((byte)rnd.Next(256), (byte)rnd.Next(256), (byte)rnd.Next(256))
                    : new SKColor((byte)(x * 255 / Math.Max(1, w - 1)), (byte)(y * 255 / Math.Max(1, h - 1)), 128);
                bmp.SetPixel(x, y, c);
            }
        using var image = SKImage.FromBitmap(bmp);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        byte[] data;
        if (ext == ".bmp") data = Encode(bmp);
        else
        {
            var fmt = ext switch { ".jpg" or ".jpeg" => SKEncodedImageFormat.Jpeg, ".webp" => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png };
            using var enc = image.Encode(fmt, 95);
            data = enc.ToArray();
        }
        File.WriteAllBytes(path, data);
        return path;
    }

    static byte[] Encode(SKBitmap bmp) => ImageTools.Encode(bmp, ImageFormat.Bmp, 100);

    public static (int W, int H) Dimensions(string path)
    {
        using var bmp = SKBitmap.Decode(path);
        Assert.NotNull(bmp);
        return (bmp.Width, bmp.Height);
    }
}
