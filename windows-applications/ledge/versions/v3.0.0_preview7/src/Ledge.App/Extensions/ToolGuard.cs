using System.Diagnostics;
using System.Runtime.Loader;

namespace Ledge.App.Extensions;

/// <summary>
/// 3.0 (A4, first step): a tool that fails can't take Ledge down. When an error comes from an extension's code, that
/// extension is named; when the error means the tool was built for another Ledge version (missing method, field or
/// type), or it keeps failing (3 errors in a minute), it is turned off and the person is told which one and why.
/// </summary>
public static class ToolGuard
{
    static readonly Dictionary<string, List<DateTime>> _recent = new();

    /// <summary>The installed extension whose code threw this, or null when it came from Ledge itself.</summary>
    public static InstalledExtension? Owner(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            foreach (var f in new StackTrace(e, false).GetFrames())
            {
                var asm = f.GetMethod()?.DeclaringType?.Assembly;
                if (asm == null) continue;
                if (AssemblyLoadContext.GetLoadContext(asm) is { Name: { } n } && n.StartsWith("ext:"))
                {
                    var id = n[4..];
                    return ExtensionManager.All.FirstOrDefault(x => x.Id == id);
                }
            }
        }
        return null;
    }

    static bool VersionMismatch(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is MissingMethodException or MissingFieldException or TypeLoadException or EntryPointNotFoundException or MissingMemberException) return true;
        return false;
    }

    /// <summary>Handles an error that nobody caught. Returns true when it came from an extension (it was dealt with here).</summary>
    public static bool Handle(Exception ex)
    {
        InstalledExtension? owner;
        try { owner = Owner(ex); } catch { return false; }
        if (owner == null) return false;
        var mismatch = VersionMismatch(ex);
        var now = DateTime.UtcNow;
        List<DateTime> list;
        lock (_recent)
        {
            if (!_recent.TryGetValue(owner.Id, out list!)) _recent[owner.Id] = list = new();
            list.Add(now);
            list.RemoveAll(t => now - t > TimeSpan.FromMinutes(1));
        }
        Log.Error($"tool {owner.Id} {owner.Manifest.Version}", ex);
        if (mismatch || list.Count >= 3)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (owner.Enabled) ExtensionManager.SetEnabled(owner, false);
                    owner.Error = mismatch ? "Turned off: it was made for another Ledge version. Update or reinstall it in Settings › Extensions."
                                           : "Turned off after repeated errors. Turn it on again in Settings › Extensions; the log has the details.";
                    Ui.Toast.Show($"{owner.Manifest.Name} was turned off: {(mismatch ? "it was made for another Ledge version" : "it kept failing")}. Ledge keeps running. See Settings › Extensions.", true, 10);
                }
                catch (Exception e2) { Log.Error("tool guard", e2); }
            });
        }
        else
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Ui.Toast.Show($"{owner.Manifest.Name} hit a problem: {ex.Message}", true, 6));
        return true;
    }
}
