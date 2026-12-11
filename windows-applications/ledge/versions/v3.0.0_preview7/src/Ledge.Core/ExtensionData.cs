namespace Ledge.Core;

/// <summary>
/// 3.0: which files in Ledge's data folder belong to which extension, for the "Sync data" switch and the export list.
/// Every extension's own folder is extension-data/&lt;id&gt;/; Ledge's own tools also keep files at the top level.
/// </summary>
public static class ExtensionData
{
    static readonly Dictionary<string, string[]> Own = new()
    {
        ["ledge.clipboard"] = new[] { "clipboard.json", "clips/", "clipboard/" },
        ["ledge.copydeck"] = new[] { "decks.json", "decks/" },
        ["ledge.launcher"] = new[] { "launcher.json" },
        ["ledge.screentext"] = new[] { "ocr-history.json", "ocr/" },
        ["ledge.calendar"] = new[] { "calendars/", "worldclocks.json" },
        ["ledge.currency"] = new[] { "rates/" },
        ["ledge.imagetools"] = new[] { "edits/" },
    };

    /// <summary>Paths relative to the data folder ("x/" = a folder) that hold extension <paramref name="id"/>'s data.</summary>
    public static IReadOnlyList<string> PathsFor(string id) =>
        (Own.TryGetValue(id, out var p) ? p : Array.Empty<string>()).Append($"extension-data/{id}/").ToList();

    /// <summary>True when <paramref name="relative"/> (a file path with '/') belongs to one of <paramref name="prefixes"/>.</summary>
    public static bool Matches(string relative, IEnumerable<string> prefixes)
    {
        var r = relative.Replace('\\', '/');
        return prefixes.Any(p => p.EndsWith('/') ? r.StartsWith(p, StringComparison.OrdinalIgnoreCase) : string.Equals(r, p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Bytes of extension <paramref name="id"/>'s data on this PC.</summary>
    public static long Size(string dataDir, string id)
    {
        long n = 0;
        foreach (var p in PathsFor(id))
        {
            var full = Path.Combine(dataDir, p.TrimEnd('/'));
            try
            {
                if (p.EndsWith('/') && Directory.Exists(full)) n += new DirectoryInfo(full).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
                else if (File.Exists(full)) n += new FileInfo(full).Length;
            }
            catch (Exception) { }
        }
        return n;
    }
}
