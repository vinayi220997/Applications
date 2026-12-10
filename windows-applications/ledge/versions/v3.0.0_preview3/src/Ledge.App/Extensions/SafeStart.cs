using Ledge.Core;

namespace Ledge.App.Extensions;

/// <summary>
/// 3.0 (I3): safe mode. A small file notes each start and which tool was being loaded. If Ledge stopped during start
/// twice in a row, the next start runs without the optional and third-party extensions (and without the tool it was
/// loading), and says which one. The file is cleared once Ledge has run for 30 seconds.
/// </summary>
public static class SafeStart
{
    static string Path => AppPaths.File("startup-check.txt");
    public static bool Active { get; private set; }
    /// <summary>The extension (or tool) Ledge was loading when it stopped last time, if known.</summary>
    public static string? Suspect { get; private set; }
    static int _failed;

    /// <summary>Called first thing at start. Returns true when this start is in safe mode.</summary>
    public static bool Begin()
    {
        try
        {
            if (File.Exists(Path))
            {
                var lines = File.ReadAllLines(Path);
                _failed = lines.Length > 0 && int.TryParse(lines[0], out var n) ? n : 0;
                Suspect = lines.Length > 1 && lines[1].Length > 0 ? lines[1] : null;
            }
            Active = _failed >= 2 && Environment.GetEnvironmentVariable("LEDGE_NO_SAFE_MODE") != "1";
            Write(_failed + 1, "");
            if (Active) Log.Info($"safe mode: Ledge stopped during start {_failed} times in a row (last loading: {Suspect ?? "unknown"})");
        }
        catch (Exception ex) { Log.Error("startup check", ex); }
        return Active;
    }

    /// <summary>Notes what is being loaded now (an extension id, or "bar:tool").</summary>
    public static void Loading(string what) { try { Write(_failed + 1, what); } catch { } }

    /// <summary>Ledge has run long enough: the start worked.</summary>
    public static void Succeeded()
    {
        try { if (File.Exists(Path)) File.Delete(Path); } catch (Exception ex) { Log.Error("startup check clear", ex); }
    }

    /// <summary>In safe mode only Ledge's pre-installed extensions start, and not the one that was loading.</summary>
    public static bool Skip(InstalledExtension e) =>
        Active && (e.Origin == ExtensionOrigin.ThirdParty || !e.Manifest.Preinstalled || (Suspect != null && (Suspect == e.Id || e.Manifest.Tools.Any(t => "bar:" + ExtensionCatalog.SillId(e.Manifest, t) == Suspect))));

    static void Write(int count, string what) => File.WriteAllLines(Path, new[] { count.ToString(), what });
}
