using Ledge.Core;
namespace Ledge.App.Platform;

/// <summary>
/// 3.0 (B4): the window handles Ledge registered as app bars (the bar and the side strip). If Ledge ended without
/// removing them (crash, killed, update), Windows keeps that screen space reserved; the next start removes them.
/// </summary>
static class AppBarRegistry
{
    static string Path => AppPaths.File("appbars.txt");
    static readonly object Gate = new();

    public static IReadOnlyList<IntPtr> Load()
    {
        try
        {
            if (!File.Exists(Path)) return Array.Empty<IntPtr>();
            return File.ReadAllLines(Path).Select(l => long.TryParse(l.Trim(), out var v) ? (IntPtr)v : IntPtr.Zero).Where(x => x != IntPtr.Zero).Distinct().ToList();
        }
        catch (Exception ex) { Log.Error("app bar list", ex); return Array.Empty<IntPtr>(); }
    }

    static void Save(IEnumerable<IntPtr> list)
    {
        try { File.WriteAllLines(Path, list.Distinct().Select(x => ((long)x).ToString())); }
        catch (Exception ex) { Log.Error("app bar list save", ex); }
    }

    public static void Remember(IntPtr h) { if (h == IntPtr.Zero) return; lock (Gate) { var l = Load().ToList(); if (!l.Contains(h)) { l.Add(h); Save(l); } } }
    public static void Forget(IntPtr h) { lock (Gate) { var l = Load().ToList(); if (l.Remove(h)) Save(l); } }
    public static void Clear() { lock (Gate) Save(Array.Empty<IntPtr>()); }
}
