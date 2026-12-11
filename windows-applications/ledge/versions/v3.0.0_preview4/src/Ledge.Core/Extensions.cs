using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ledge.Sdk;

namespace Ledge.Core;

// =====================================================================================================
//  Extensions: manifests, .ledgeext packages (a zip with extension.json at its root), the two folders
//  (Ledge's own extensions and third-party ones) and which extensions are turned on.
//  Loading the DLLs and showing them on the bar is in Ledge.App (ExtensionManager).
// =====================================================================================================

public enum ExtensionOrigin { BuiltIn, ThirdParty }

/// <summary>Turned on or off, and which built-in extensions the user removed (so they aren't put back).</summary>
public sealed class ExtensionState
{
    public Dictionary<string, bool> Enabled { get; set; } = new();
    public List<string> RemovedBuiltIns { get; set; } = new();
    /// <summary>Third-party folders Ledge has already seen (a folder copied in by hand starts turned off).</summary>
    public List<string> Seen { get; set; } = new();
}

public static class ExtensionCatalog
{
    public const string PackageExtension = ".ledgeext";
    public const string ManifestName = "extension.json";
    public const long MaxPackageBytes = 200L * 1024 * 1024;
    public const int MaxEntries = 5000;
    /// <summary>The SDK version this Ledge provides.</summary>
    public static readonly Version SdkVersion = new(1, 1);
    public static readonly string[] KnownPermissions = { "clipboard", "network", "files", "browser", "secrets", "screen" };

    static readonly Regex IdRx = new(@"^[a-z0-9][a-z0-9\-]*(\.[a-z0-9][a-z0-9\-]*)+$");
    static readonly Regex ToolRx = new(@"^[a-z0-9][a-z0-9\-]{0,40}$");

    public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string Root => Path.Combine(AppPaths.DataDir, "extensions");
    public static string BuiltInFolder => Path.Combine(Root, "ledge");
    public static string ThirdPartyFolder => Path.Combine(Root, "third-party");
    public static string DataFolderFor(string id) => Path.Combine(AppPaths.DataDir, "extension-data", id);
    public static string StatePath => Path.Combine(Root, "extensions.json");

    /// <summary>The bar id of an extension's tool: "ext:publisher.name/tool".</summary>
    public static string SillId(string extensionId, string toolId) => $"ext:{extensionId}/{toolId}";
    /// <summary>The bar id of one of an extension's tools: a Ledge tool keeps its own id ("clipboard"), others get "ext:…".</summary>
    public static string SillId(ExtensionManifest m, ManifestTool t) => m.IsTool ? t.Id : SillId(m.Id, t.Id);

    /// <summary>Why a manifest can't be used, or null when it's fine.</summary>
    public static string? Problem(ExtensionManifest? m)
    {
        if (m == null) return "extension.json is missing or isn't valid JSON.";
        if (!IdRx.IsMatch(m.Id ?? "") || m.Id!.Length > 80) return $"The id \"{m.Id}\" isn't valid. Use lower-case \"publisher.name\".";
        if (string.IsNullOrWhiteSpace(m.Name)) return "The extension has no name.";
        if (!System.Version.TryParse(m.Version, out _)) return $"The version \"{m.Version}\" isn't a version number like 1.0.0.";
        if (string.IsNullOrWhiteSpace(m.Assembly) || !m.Assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || m.Assembly.Contains("..") || Path.IsPathRooted(m.Assembly))
            return "\"assembly\" must be the extension's DLL inside its folder.";
        if (m.IsTool) { if (m.Sills.Count == 0 || m.Sills.Count != m.Tools.Count) return "A \"tool\" extension lists its tool classes in \"sills\" and each tool in \"tools\"."; }
        else if (string.IsNullOrWhiteSpace(m.Entry)) return "\"entry\" must name the class that implements ILedgeExtension.";
        if (!System.Version.TryParse(m.Sdk.Contains('.') ? m.Sdk : m.Sdk + ".0", out var sdk)) return $"\"sdk\" \"{m.Sdk}\" isn't a version.";
        if (sdk.Major != SdkVersion.Major || sdk > SdkVersion) return $"It needs Ledge extension SDK {m.Sdk}; this Ledge has {SdkVersion}. Update Ledge or the extension.";
        if (m.Tools.Count > 10) return "An extension can add up to 10 tools.";
        foreach (var t in m.Tools)
            if (!ToolRx.IsMatch(t.Id ?? "") || string.IsNullOrWhiteSpace(t.Title)) return $"Tool \"{t.Id}\" needs a lower-case id and a title.";
        if (m.Tools.Select(t => t.Id).Distinct().Count() != m.Tools.Count) return "Two tools have the same id.";
        return null;
    }

    public static ExtensionManifest? ReadManifest(string folder)
    {
        try
        {
            var f = Path.Combine(folder, ManifestName);
            return File.Exists(f) ? JsonSerializer.Deserialize<ExtensionManifest>(File.ReadAllText(f), Json) : null;
        }
        catch { return null; }
    }

    /// <summary>Reads extension.json from a package without extracting it.</summary>
    public static ExtensionManifest ReadPackage(string package)
    {
        using var zip = ZipFile.OpenRead(package);
        var e = zip.GetEntry(PackageRoot(zip) + ManifestName) ?? throw new InvalidDataException("This isn't a Ledge extension: extension.json is missing.");
        if (e.Length > 256 * 1024) throw new InvalidDataException("extension.json is too large.");
        using var s = e.Open();
        var m = JsonSerializer.Deserialize<ExtensionManifest>(s, Json);
        if (Problem(m) is { } p) throw new InvalidDataException(p);
        return m!;
    }

    /// <summary>Where extension.json sits in a package: at the root, or inside one top folder (a zipped folder, 2.9).</summary>
    static string PackageRoot(ZipArchive zip)
    {
        if (zip.GetEntry(ManifestName) != null) return "";
        var tops = zip.Entries.Select(x => x.FullName.Replace('\\', '/')).Select(n => n.Contains('/') ? n[..(n.IndexOf('/') + 1)] : "").Distinct().ToList();
        return tops.Count == 1 && tops[0].Length > 0 && zip.GetEntry(tops[0] + ManifestName) != null ? tops[0] : "";
    }

    /// <summary>Package files Ledge accepts: .ledgeext, or the same zip named .zip (2.9).</summary>
    public static bool IsPackageFile(string path) =>
        path.EndsWith(PackageExtension, StringComparison.OrdinalIgnoreCase) || path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>Extracts a package into root/id (replacing an older copy). Entries that would land outside the folder,
    /// oversized packages and packages without the DLL are refused. Returns the manifest and folder.</summary>
    public static (ExtensionManifest Manifest, string Folder) Install(string package, string root)
    {
        var info = new FileInfo(package);
        if (!info.Exists) throw new FileNotFoundException("The extension file wasn't found.", package);
        if (info.Length > MaxPackageBytes) throw new InvalidDataException("The extension file is too large (over 200 MB).");
        var m = ReadPackage(package);
        var temp = Path.Combine(root, ".installing-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(temp);
        var tempFull = Path.GetFullPath(temp) + Path.DirectorySeparatorChar;
        try
        {
            using (var zip = ZipFile.OpenRead(package))
            {
                if (zip.Entries.Count > MaxEntries) throw new InvalidDataException("The extension has too many files.");
                long total = 0;
                var prefix = PackageRoot(zip);
                foreach (var e in zip.Entries)
                {
                    total += e.Length;
                    if (total > MaxPackageBytes * 3) throw new InvalidDataException("The extension unpacks to too much data.");
                    var name = e.FullName.Replace('\\', '/');
                    if (prefix.Length > 0) { if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue; name = name[prefix.Length..]; if (name.Length == 0) continue; }
                    var dest = Path.GetFullPath(Path.Combine(temp, name));
                    if (!dest.StartsWith(tempFull, StringComparison.Ordinal)) throw new InvalidDataException($"The package has a file outside its folder ({e.FullName}). It was not installed.");
                    if (e.FullName.EndsWith('/')) { Directory.CreateDirectory(dest); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    e.ExtractToFile(dest, overwrite: true);
                }
            }
            if (!File.Exists(Path.Combine(temp, m.Assembly))) throw new InvalidDataException($"The package doesn't contain {m.Assembly}.");
            var folder = Path.Combine(root, m.Id);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.Move(temp, folder);
            return (m, folder);
        }
        catch
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
            throw;
        }
    }

    /// <summary>Makes a package from a folder that has extension.json (used by the build and by extension authors).</summary>
    public static void Pack(string folder, string package)
    {
        if (Problem(ReadManifest(folder)) is { } p) throw new InvalidDataException(p);
        if (File.Exists(package)) File.Delete(package);
        ZipFile.CreateFromDirectory(folder, package, CompressionLevel.Optimal, includeBaseDirectory: false);
    }

    /// <summary>-1, 0 or 1 comparing two version texts (bad text counts as 0.0).</summary>
    public static int CompareVersions(string a, string b)
    {
        System.Version.TryParse(a, out var va); System.Version.TryParse(b, out var vb);
        return (va ?? new System.Version(0, 0)).CompareTo(vb ?? new System.Version(0, 0));
    }

    public static ExtensionState LoadState()
    {
        try { return File.Exists(StatePath) ? JsonSerializer.Deserialize<ExtensionState>(File.ReadAllText(StatePath), Json) ?? new() : new(); }
        catch { return new(); }
    }

    public static void SaveState(ExtensionState s)
    {
        Directory.CreateDirectory(Root);
        var tmp = StatePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json));
        File.Move(tmp, StatePath, overwrite: true);
    }
}
