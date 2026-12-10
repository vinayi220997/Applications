using QRCoder;
using SkiaSharp;

namespace Ledge.Core;

public static class QrTools
{
    /// <summary>PNG QR code, error correction M, quiet zone 2 modules (like the public extension's defaults).</summary>
    public static byte[] Png(string text, int pixelsPerModule = 20, bool dark = false)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data);
        var fg = dark ? new byte[] { 255, 255, 255 } : new byte[] { 0, 0, 0 };
        var bg = dark ? new byte[] { 0, 0, 0 } : new byte[] { 255, 255, 255 };
        return png.GetGraphic(pixelsPerModule, fg, bg, drawQuietZones: true);
    }

    public static string Svg(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(10);
    }

    /// <summary>Writes the QR code in the format implied by the file extension (.png, .jpg, .webp, .svg).</summary>
    public static void Save(string text, string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".svg") { File.WriteAllText(path, Svg(text)); return; }
        var png = Png(text);
        if (ext == ".png") { File.WriteAllBytes(path, png); return; }
        using var bmp = SKBitmap.Decode(png);
        var fmt = ext switch { ".jpg" or ".jpeg" => SKEncodedImageFormat.Jpeg, ".webp" => SKEncodedImageFormat.Webp, _ => throw new NotSupportedException(ext) };
        using var img = SKImage.FromBitmap(bmp);
        using var enc = img.Encode(fmt, 95);
        File.WriteAllBytes(path, enc.ToArray());
    }
}

/// <summary>Shortens URLs with is.gd (free, no account).</summary>
public sealed class UrlShortener
{
    readonly HttpClient _http;
    public UrlShortener(HttpClient? http = null) => _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

    public async Task<string> ShortenAsync(string url, CancellationToken ct = default)
    {
        if (!ClipClassifier.IsUrl(url)) throw new ArgumentException("Not a web address", nameof(url));
        var resp = await _http.GetAsync("https://is.gd/create.php?format=simple&url=" + Uri.EscapeDataString(url.Trim()), ct);
        var body = (await resp.Content.ReadAsStringAsync(ct)).Trim();
        if (!resp.IsSuccessStatusCode || !body.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Shortening failed: " + (body.Length > 200 ? body[..200] : body));
        return body;
    }
}

public sealed record BrowserInfo(string Name, string ExeName);

public static class Browsers
{
    public static readonly IReadOnlyList<BrowserInfo> Known = new List<BrowserInfo>
    {
        new("Microsoft Edge", "msedge.exe"), new("Google Chrome", "chrome.exe"), new("Mozilla Firefox", "firefox.exe"),
        new("Brave", "brave.exe"), new("Opera", "opera.exe"), new("Vivaldi", "vivaldi.exe"), new("Zen", "zen.exe"),
    };

    public static BrowserInfo? FromProcess(string? exe) =>
        exe == null ? null : Known.FirstOrDefault(b => string.Equals(b.ExeName, Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase));
}

/// <summary>3.0: removes tracking parts from a link (utm_*, fbclid, gclid …) and keeps everything else as it was.</summary>
public static class LinkCleaner
{
    static readonly HashSet<string> Drop = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid", "gclid", "dclid", "gbraid", "wbraid", "msclkid", "yclid", "mc_cid", "mc_eid", "igshid", "_hsenc", "_hsmi",
        "mkt_tok", "oly_anon_id", "oly_enc_id", "vero_id", "si", "ref_src", "spm",
    };

    public static bool IsTracking(string name) => name.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) || Drop.Contains(name);

    /// <summary>The cleaned link, or the text unchanged when it isn't an http(s) link.</summary>
    public static string Clean(string url)
    {
        url = (url ?? "").Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return url;
        var q = url.IndexOf('?');
        if (q < 0) return url;
        var hash = url.IndexOf('#', q);
        var query = hash < 0 ? url[(q + 1)..] : url[(q + 1)..hash];
        var kept = query.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !IsTracking(Uri.UnescapeDataString(p.Split('=')[0]))).ToList();
        return url[..q] + (kept.Count > 0 ? "?" + string.Join("&", kept) : "") + (hash < 0 ? "" : url[hash..]);
    }
}
