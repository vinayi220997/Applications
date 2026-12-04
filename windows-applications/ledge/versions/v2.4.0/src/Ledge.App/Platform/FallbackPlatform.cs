using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Ledge.Core;

namespace Ledge.App.Platform;

/// <summary>
/// Non-Windows stand-in so the UI can run (used for automated UI smoke tests on Linux).
/// Docking, hotkeys, media and pixel reading are no-ops here; clipboard is text-only.
/// </summary>
public sealed class FallbackPlatform : IPlatform
{
    public string Name => "Fallback (" + Environment.OSVersion.Platform + ")";
    public Func<TopLevel?> TopLevelProvider { get; set; } = () => null;
    readonly CpuUsageCalculator _cpu = new();
    string? _lastText;
    DispatcherTimer? _poll;

    public PixelRect DockBar(Window bar, LedgeSettings s, Screen screen)
    {
        var t = (int)Math.Round(s.Thickness * screen.Scaling);
        var wa = screen.WorkingArea;
        var rect = s.Edge switch
        {
            DockEdge.Top => new PixelRect(wa.X, wa.Y, wa.Width, t),
            DockEdge.Left => new PixelRect(wa.X, wa.Y, t, wa.Height),
            DockEdge.Right => new PixelRect(wa.Right - t, wa.Y, t, wa.Height),
            _ => new PixelRect(wa.X, wa.Bottom - t, wa.Width, t),
        };
        bar.Position = rect.Position;
        return rect;
    }

    public void UndockBar(Window bar) { }
    public bool IsBarRegistered => false;
    public bool FocusRunning(string exePath) => false;
    public bool IsSideReserved { get; private set; }
    public PixelRect ReserveSide(Window w, Screen screen, bool right, int widthPx)
    {
        IsSideReserved = true;
        var wa = screen.WorkingArea;
        widthPx = Math.Min(widthPx, wa.Width / 2);
        _strip = new PixelRect(right ? wa.Right - widthPx : wa.X, wa.Y, widthPx, wa.Height);
        return _strip.Value;
    }
    PixelRect? _strip;
    public void ReleaseSide(Window w) { IsSideReserved = false; _strip = null; }
    /// <summary>Like Windows, the work area shrinks while a strip is reserved.</summary>
    public PixelRect WorkArea(Window w, Screen screen)
    {
        var wa = screen.WorkingArea;
        if (_strip is not { } r) return wa;
        return r.X <= wa.X ? new PixelRect(r.Right, wa.Y, wa.Right - r.Right, wa.Height) : new PixelRect(wa.X, wa.Y, r.X - wa.X, wa.Height);
    }
    public void PlaceWindow(Window w, PixelRect r)
    {
        var sc = w.RenderScaling;
        w.Width = r.Width / sc; w.Height = r.Height / sc;
        w.Position = r.Position;
    }
    public void HideFromTaskSwitcher(Window w) { }
    public void ExcludeFromCapture(TopLevel w, bool exclude) { }
    public bool RegisterHotkey(int id, string hotkey, Action callback) => false;
    public void UnregisterHotkey(int id) { }

    public event Action<ClipItem, byte[]?>? Copied;

    public void StartClipboardWatch()
    {
        _poll = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, async (_, _) =>
        {
            try
            {
                var text = await GetClipboardTextAsync();
                if (!string.IsNullOrEmpty(text) && text != _lastText) { _lastText = text; Copied?.Invoke(ClipClassifier.FromText(text), null); }
            }
            catch { }
        });
        _poll.Start();
    }

    public async Task SetClipboardAsync(ClipItem item, string imageDir)
    {
        var text = item.Kind == ClipKind.Files ? string.Join("\n", item.Files ?? new()) : item.Text ?? "";
        _lastText = text;
        await SetClipboardTextAsync(text);
    }

    public Task PasteAsync(ClipItem item, string imageDir) => SetClipboardAsync(item, imageDir);

    public async Task<string?> GetClipboardTextAsync()
    {
        var cb = TopLevelProvider()?.Clipboard;
        return cb == null ? null : await cb.GetTextAsync();
    }

    public async Task SetClipboardTextAsync(string text, bool addToHistory = false)
    {
        var cb = TopLevelProvider()?.Clipboard;
        _lastText = text; // the poll must not record Ledge's own writes a second time
        if (cb != null) await cb.SetTextAsync(text);
        if (addToHistory && !string.IsNullOrEmpty(text)) Copied?.Invoke(ClipClassifier.FromText(text), null);
    }

    public Task SetClipboardImageAsync(byte[] png, bool addToHistory = false)
    {
        LastClipboardImage = png;
        if (addToHistory)
        {
            using var bmp = SkiaSharp.SKBitmap.Decode(png);
            if (bmp != null) Copied?.Invoke(new ClipItem { Kind = ClipKind.Image, ImageWidth = bmp.Width, ImageHeight = bmp.Height }, png);
        }
        return Task.CompletedTask;
    }
    /// <summary>Self-test hook: the "clipboard" picture on systems without a real clipboard bridge.</summary>
    public static byte[]? LastClipboardImage { get; set; }
    public Task<byte[]?> GetClipboardImageAsync() => Task.FromResult(LastClipboardImage);
    public Task<IReadOnlyList<string>> GetClipboardFilesAsync() => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());

    public string? LastForegroundProcess => null;
    public void SendKeysToLastApp(KeyChord chord) { }
    public bool FocusPasteTarget() => false;
    public bool PasteTargetInFront() => false;
    public void SendChordNow(KeyChord chord) { }
    public Task<bool> WaitForModifiersReleasedAsync(int timeoutMs) => Task.FromResult(true);
    public void PollForeground() { }

    public Task<MediaInfo?> GetMediaAsync() => Task.FromResult<MediaInfo?>(null);
    public Task MediaAsync(MediaAction action) => Task.CompletedTask;

    public PerfSample SamplePerf()
    {
        double? cpu = null;
        ulong total = 0, avail = 0;
        try
        {
            var parts = File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(ulong.Parse).ToArray();
            ulong idle = parts[3] + parts[4], user = parts[0] + parts[1], all = 0;
            foreach (var p in parts) all += p;
            cpu = _cpu.Next(idle, all - user, user); // "kernel" includes idle, as on Windows
            foreach (var line in File.ReadLines("/proc/meminfo"))
            {
                if (line.StartsWith("MemTotal:")) total = ulong.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]) * 1024;
                if (line.StartsWith("MemAvailable:")) avail = ulong.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]) * 1024;
            }
        }
        catch { }
        var used = total - avail;
        return new PerfSample(cpu, total == 0 ? 0 : used * 100.0 / total, used, total, null);
    }

    public Rgba? PixelAtCursor() => null;
    public PixelPoint CursorPosition() => default;
    public void SetAutoStart(bool enabled) { }
    public bool GetAutoStart() => false;
    public IReadOnlyList<InstalledBrowser> InstalledBrowsers() => Array.Empty<InstalledBrowser>();

    public void Open(string target, string arguments = "", bool asAdmin = false)
    {
        try { Process.Start(new ProcessStartInfo("xdg-open", target) { UseShellExecute = false }); } catch { }
    }

    public void OpenWith(string exe, string argument) { try { Process.Start(exe, argument); } catch { } }
    public void ShowInFolder(string path) => Open(Path.GetDirectoryName(path) ?? path);
    public byte[]? FileIconPng(string path) => null;
    public string Protect(string secret) => secret;
    public string Unprotect(string data) => data;

    /// <summary>What Keep Awake last asked for (there's no power request on this platform; read by the self-test).</summary>
    public (bool System, bool Display) AwakeRequest { get; private set; }
    public void SetKeepAwake(bool system, bool display) => AwakeRequest = (system, system && display);
    /// <summary>LEDGE_TEST_POWER="battery,45" or "ac,80" lets the self-test act as a laptop.</summary>
    public static string? TestPower;
    public PowerState? GetPowerState()
    {
        var v = TestPower ?? Environment.GetEnvironmentVariable("LEDGE_TEST_POWER");
        if (string.IsNullOrEmpty(v)) return null;
        var p = v.Split(',');
        return new PowerState(p[0] == "battery", p.Length > 1 && int.TryParse(p[1], out var n) ? n : null);
    }
    public double? MonitorPxPerMm(int x, int y) => null;
    /// <summary>Last window shape asked for (no window regions here; read by the self-test).</summary>
    public PixelPoint[]? LastShape { get; private set; }
    public void SetWindowShape(Window w, PixelPoint[]? polygon) => LastShape = polygon;
}
