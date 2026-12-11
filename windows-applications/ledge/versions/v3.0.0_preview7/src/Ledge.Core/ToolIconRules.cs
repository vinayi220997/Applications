namespace Ledge.Core;

/// <summary>
/// 3.0.0_UI1: the rules for tool icon pictures (3D and Flat styles), for Ledge's own tools and for extensions.
/// Written out for extension makers in extensions/CREATING_EXTENSIONS.md › "Tool icons".
/// </summary>
public static class ToolIconRules
{
    public static readonly string[] Styles = { "Normal", "Colourful", "3D", "Flat" };
    public const int MinPixels = 32, MaxPixels = 256, RecommendedPixels = 64;
    public const long MaxBytes = 200 * 1024;

    /// <summary>"3D" → "3d", "Flat" → "flat"; null for styles without pictures.</summary>
    public static string? PictureKind(string? style) => style switch { "3D" => "3d", "Flat" => "flat", _ => null };

    /// <summary>Null when <paramref name="file"/> is a usable icon picture, else the reason it isn't.</summary>
    public static string? Check(string file)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists) return "file not found";
            if (info.Length > MaxBytes) return $"larger than {MaxBytes / 1024} KB";
            using var f = File.OpenRead(file);
            var h = new byte[24];
            if (f.Read(h, 0, 24) < 24 || h[0] != 0x89 || h[1] != (byte)'P' || h[2] != (byte)'N' || h[3] != (byte)'G') return "not a PNG";
            int w = h[16] << 24 | h[17] << 16 | h[18] << 8 | h[19], ht = h[20] << 24 | h[21] << 16 | h[22] << 8 | h[23];
            if (w != ht) return $"not square ({w}×{ht})";
            if (w < MinPixels || w > MaxPixels) return $"{w} px; must be {MinPixels} to {MaxPixels} px";
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>A picture path from extension.json, resolved inside the extension's folder (never outside it).</summary>
    public static string? Resolve(string extensionFolder, string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) return null;
        var root = Path.GetFullPath(extensionFolder);
        var full = Path.GetFullPath(Path.Combine(root, relative));
        return full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
    }
}
