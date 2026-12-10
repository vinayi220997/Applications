using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ledge.App.Platform;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Performance
public sealed class PerfSill : Sill
{
    public override string Id => "perf";
    public override string Title => "System performance";
    public override MaterialIconKind Icon => MaterialIconKind.Speedometer;

    public override string? BarText
    {
        get
        {
            var p = AppHost.LastPerf;
            if (p == null) return null;
            var parts = new List<string>();
            if (AppHost.Settings.ShowCpu && p.Cpu is { } c) parts.Add($"CPU {c:0}%");
            if (AppHost.Settings.ShowRam) parts.Add($"RAM {p.RamPercent:0}%");
            if (AppHost.Settings.ShowGpu && p.Gpu is { } g) parts.Add($"GPU {g:0}%");
            return string.Join("  ", parts);
        }
    }

    public override Control CreatePanel()
    {
        Control Metric(string name, Func<PerfSample, double?> get, Func<PerfSample, string> detail, Color color)
        {
            var value = U.Title("—");
            var cap = U.Caption("");
            var line = new Polyline { Stroke = new SolidColorBrush(color), StrokeThickness = 2 };
            var canvas = new Canvas { Height = 48, Width = 350, Children = { line } };
            return U.Live(U.Card(U.Col(4, U.Row(8, U.Text(name, 14), value), cap, canvas)), () =>
            {
                var p = AppHost.LastPerf;
                if (p == null) return;
                var v = get(p);
                value.Text = v is { } d ? $"{d:0}%" : "n/a";
                cap.Text = detail(p);
                var pts = AppHost.PerfHistory.Select((s, i) => new Point(i * 350.0 / 59, 48 - (get(s) ?? 0) * 48 / 100)).ToList();
                line.Points = pts;
            });
        }
        return U.Col(8,
            Metric("CPU", p => p.Cpu, _ => $"{Environment.ProcessorCount} logical processors", Color.Parse("#3B82F6")),
            Metric("Memory", p => p.RamPercent, p => $"{Bytes.Format(p.RamUsed)} of {Bytes.Format(p.RamTotal)} in use", Color.Parse("#A855F7")),
            Metric("GPU", p => p.Gpu, p => p.Gpu == null ? "GPU counters aren't available on this PC" : "Busiest GPU engine", Color.Parse("#10B981")),
            U.Btn("Open Task Manager", () => AppHost.Platform.Open("taskmgr.exe"), MaterialIconKind.OpenInNew));
    }
}
