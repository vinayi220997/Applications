using System.Diagnostics;
using Avalonia;
using Ledge.Core;
using SkiaSharp;

namespace Ledge.App.Platform;

/// <summary>What to record: a screen area, or (with <paramref name="Window"/>) one window's own pixels, which keep
/// recording while you work in other windows in front of it. <paramref name="Area"/> is then the window's frame at the start.</summary>
public sealed record RecordRequest(PixelRect Area, string OutputPath, RecordingOptions Options, IntPtr Window = default);

/// <summary>One screen recording: start, pause, resume, stop (which finishes the file).</summary>
public interface IScreenRecorder : IDisposable
{
    Task StartAsync(RecordRequest request);
    void Pause();
    void Resume();
    /// <summary>Stops and finishes the file. Throws if the file couldn't be written.</summary>
    Task StopAsync();
    TimeSpan Elapsed { get; }
    bool Paused { get; }
    /// <summary>Sound that couldn't be recorded (for example "Microphone: turned off in Windows privacy settings"), or empty.</summary>
    string AudioNote { get; }
    /// <summary>A recent frame, for the thumbnail after recording.</summary>
    SKBitmap? LastFrame { get; }
    /// <summary>Raised (on any thread) when recording stops by itself because something failed.</summary>
    event Action<string>? Failed;
}

/// <summary>Stand-in for systems without Windows' encoder: FFmpeg grabs the X display into H.264 segments (one per
/// stretch between pauses) and joins them on Stop. "Device audio" is a test tone here, since there's no sound device.</summary>
public sealed class FfmpegRecorder : IScreenRecorder
{
    readonly RecordingClock _clock = new();
    RecordRequest? _req;
    Process? _proc;
    readonly List<string> _segments = new();
    string _dir = "";
    public event Action<string>? Failed;
    public TimeSpan Elapsed => _clock.Elapsed;
    public bool Paused => _clock.Paused;
    public string AudioNote { get; private set; } = "";
    SKBitmap? _last;
    public SKBitmap? LastFrame => _last?.Copy();

    public async Task StartAsync(RecordRequest request)
    {
        if (!File.Exists("/usr/bin/ffmpeg")) throw new InvalidOperationException("Screen recording needs Windows (or FFmpeg on this system).");
        _req = request;
        _dir = Path.Combine(StorageUsage.TempDir, "rec-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        if (request.Options.Microphone) AudioNote = "Microphone: not available on this system";
        StartSegment();
        await Task.Delay(300);
        if (_proc is { HasExited: true }) throw new InvalidOperationException("FFmpeg didn't start: " + await _proc.StandardError.ReadToEndAsync());
        _clock.Start();
    }

    void StartSegment()
    {
        var r = _req!;
        var a = r.Area; var o = r.Options;
        var (ow, oh) = RecordingMath.OutputSize(a.Width, a.Height, o.Resolution);
        var seg = Path.Combine(_dir, $"seg{_segments.Count}.mp4");
        _segments.Add(seg);
        var display = Environment.GetEnvironmentVariable("DISPLAY") ?? ":0";
        var audio = o.DeviceAudio ? "-f lavfi -i sine=frequency=440:sample_rate=48000 " : "";
        var input = r.Window != IntPtr.Zero
            ? $"-window_id {(long)r.Window} -i {display} "   // one window: follows it, even behind others (X stand-in)
            : $"-video_size {a.Width}x{a.Height} -i {display}+{a.X},{a.Y} ";
        var args = $"-hide_banner -loglevel error -y -f x11grab -draw_mouse {(o.ShowCursor ? 1 : 0)} -framerate {o.Fps} {input}{audio}" +
                   $"-vf scale={ow}:{oh} -c:v libx264 -preset ultrafast -pix_fmt yuv420p -b:v {RecordingMath.Bitrate(ow, oh, o.Fps, o.Quality)} " +
                   (o.DeviceAudio ? "-c:a aac -b:a 192k -shortest " : "") + $"\"{seg}\"";
        _proc = Process.Start(new ProcessStartInfo("/usr/bin/ffmpeg", args) { RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false })!;
    }

    async Task EndSegment()
    {
        if (_proc == null || _proc.HasExited) return;
        try { await _proc.StandardInput.WriteAsync("q"); await _proc.StandardInput.FlushAsync(); } catch { }
        var done = _proc.WaitForExitAsync();
        if (await Task.WhenAny(done, Task.Delay(8000)) != done) { try { _proc.Kill(); } catch { } }
        _proc = null;
    }

    public void Pause()
    {
        if (_clock.Paused) return;
        _clock.Pause();
        Task.Run(EndSegment).Wait();   // not on the UI thread's context (it would wait for itself)
        Grab();
    }

    public void Resume()
    {
        if (!_clock.Paused) return;
        StartSegment();
        _clock.Resume();
    }

    void Grab()
    {
        try { var f = _req!.Window != IntPtr.Zero ? AppHost.Platform.CaptureWindow(_req.Window) : AppHost.Platform.CaptureScreen(_req.Area); if (f != null) { _last?.Dispose(); _last = f; } } catch { }
    }

    public async Task StopAsync()
    {
        if (!_clock.Paused) { Grab(); await EndSegment(); }
        _clock.Stop();
        var parts = _segments.Where(s => File.Exists(s) && new FileInfo(s).Length > 0).ToList();
        if (parts.Count == 0) throw new InvalidOperationException("Nothing was recorded.");
        var list = Path.Combine(_dir, "list.txt");
        await File.WriteAllLinesAsync(list, parts.Select(p => $"file '{p}'"));
        using var p = Process.Start(new ProcessStartInfo("/usr/bin/ffmpeg", $"-nostdin -hide_banner -loglevel error -y -f concat -safe 0 -i \"{list}\" -c copy \"{_req!.OutputPath}\"") { RedirectStandardError = true, UseShellExecute = false })!;
        var err = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new InvalidOperationException("Couldn't finish the video: " + err.Trim());
        try { Directory.Delete(_dir, true); } catch { }
    }

    public void Dispose()
    {
        try { _proc?.Kill(); } catch { }
        _last?.Dispose(); _last = null;
    }

    internal void RaiseFailed(string m) => Failed?.Invoke(m);
}
