using System.Text;
using Ledge.App.Ui;

namespace Ledge.App;

/// <summary>3.0 (I5): one text block for bug reports: versions, screens and bar placement, extensions, timing, recent log.</summary>
public static class Diagnostics
{
    public static string Collect(int logLines = 200)
    {
        var sb = new StringBuilder();
        var s = AppHost.Settings;
        sb.AppendLine($"Ledge {AppHost.Version} · {AppHost.Platform.Name} · {Environment.OSVersion} · .NET {Environment.Version}");
        sb.AppendLine($"Time {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine();
        sb.AppendLine("Screens");
        var bar = App.Bar;
        if (bar != null)
            foreach (var sc in bar.Screens.All)
                sb.AppendLine($"  {(sc.IsPrimary ? "primary " : "")}bounds {sc.Bounds}, work area {sc.WorkingArea}, scale {sc.Scaling:0.##}");
        sb.AppendLine($"Bar: {(s.Floating ? "floating" : s.Edge.ToString())}, size {s.Thickness}, reserve space {s.ReserveSpace}, monitor {s.MonitorIndex}, docked at {bar?.DockedRect}");
        sb.AppendLine($"Side panel: reserve {s.ExpandedReserve}, width {s.ExpandedWidth}, reserved now {AppHost.Platform.IsSideReserved} {SidePanelWindow.ReservedRect}");
        sb.AppendLine($"Profile: {s.CurrentProfile.Name}, {s.CurrentProfile.Spaces.Count} spaces ({string.Join(", ", s.CurrentProfile.Spaces.Select(x => $"{x.Name}{(x.Hidden ? " hidden" : "")}: {x.Items.Count}"))}), {s.Profiles.Count} profiles");
        sb.AppendLine(BarWindow.LastBuildTiming);
        sb.AppendLine();
        sb.AppendLine("Extensions");
        foreach (var e in Extensions.ExtensionManager.All)
            sb.AppendLine($"  {e.Id} {e.Manifest.Version}: {(e.Enabled ? "on" : "off")}{(e.Running ? ", running" : "")}{(e.Error != null ? ", " + e.Error : "")}");
        sb.AppendLine();
        sb.AppendLine($"Last {logLines} log lines");
        try
        {
            if (File.Exists(Log.PathName))
            {
                using var fs = new FileStream(Log.PathName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var r = new StreamReader(fs);
                var lines = r.ReadToEnd().Split('\n');
                foreach (var l in lines.Skip(Math.Max(0, lines.Length - logLines))) sb.AppendLine(l.TrimEnd('\r'));
            }
        }
        catch (Exception ex) { sb.AppendLine("(log not readable: " + ex.Message + ")"); }
        // the user's own folder name stays out of reports
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var text = sb.ToString();
        return home.Length > 3 ? text.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase) : text;
    }
}
