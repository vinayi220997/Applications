using System.Diagnostics;
using System.Globalization;

namespace Ledge.App.Ui;

/// <summary>
/// Screen recording 1.1.0: the video work behind the editor. Windows uses its own video tools (Windows.Media.Editing:
/// nothing to download); elsewhere FFmpeg (for Ledge's Linux test runs).
/// </summary>
public static class VideoEdit
{
    /// <summary>The length and picture size of a video.</summary>
    public static async Task<(TimeSpan Length, int Width, int Height)> InfoAsync(string path)
    {
#if WINDOWS
        var clip = await Clip(path);
        var p = clip.GetVideoEncodingProperties();
        return (clip.OriginalDuration, (int)p.Width, (int)p.Height);
#else
        var o = await Run("ffprobe", $"-v error -select_streams v:0 -show_entries stream=width,height:format=duration -of csv=p=0:s=, \"{path}\"");
        var parts = o.Split(new[] { ',', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        return (TimeSpan.FromSeconds(double.Parse(parts[^1], CultureInfo.InvariantCulture)), int.Parse(parts[0]), int.Parse(parts[1]));
#endif
    }

    /// <summary>The picture at <paramref name="at"/>, as PNG or JPEG bytes, <paramref name="width"/> pixels wide.</summary>
    public static async Task<byte[]> FrameAsync(string path, TimeSpan at, int width, int height)
    {
#if WINDOWS
        var comp = new Windows.Media.Editing.MediaComposition();
        comp.Clips.Add(await Clip(path));
        if (at >= comp.Duration) at = comp.Duration - TimeSpan.FromMilliseconds(40);
        if (at < TimeSpan.Zero) at = TimeSpan.Zero;
        using var s = await comp.GetThumbnailAsync(at, width, height, Windows.Media.Editing.VideoFramePrecision.NearestFrame);
        using var net = System.IO.WindowsRuntimeStreamExtensions.AsStreamForRead(s);
        using var m = new MemoryStream(); await net.CopyToAsync(m); return m.ToArray();
#else
        var tmp = Path.Combine(Path.GetTempPath(), "ledge-frame-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            await Run("ffmpeg", $"-v error -y -ss {at.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture)} -i \"{path}\" -frames:v 1 -vf scale={width}:{height} \"{tmp}\"");
            return await File.ReadAllBytesAsync(tmp);
        }
        finally { try { File.Delete(tmp); } catch { } }
#endif
    }

    /// <summary>Saves the part from <paramref name="start"/> to <paramref name="end"/> as a new MP4 (sound kept).</summary>
    public static async Task TrimAsync(string path, TimeSpan start, TimeSpan end, string output, IProgress<double>? progress = null)
    {
#if WINDOWS
        var clip = await Clip(path);
        clip.TrimTimeFromStart = start;
        clip.TrimTimeFromEnd = clip.OriginalDuration - end < TimeSpan.Zero ? TimeSpan.Zero : clip.OriginalDuration - end;
        var comp = new Windows.Media.Editing.MediaComposition();
        comp.Clips.Add(clip);
        var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(output)!);
        var file = await folder.CreateFileAsync(Path.GetFileName(output), Windows.Storage.CreationCollisionOption.ReplaceExisting);
        var op = comp.RenderToFileAsync(file, Windows.Media.Editing.MediaTrimmingPreference.Precise);
        if (progress != null) op.Progress = (_, p) => progress.Report(p / 100.0);
        var r = await op;
        if (r != Windows.Media.Transcoding.TranscodeFailureReason.None) throw new InvalidOperationException("Windows couldn't save the video: " + r);
#else
        var len = (end - start).TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture);
        await Run("ffmpeg", $"-v error -y -ss {start.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture)} -i \"{path}\" -t {len} -c:v libx264 -preset veryfast -pix_fmt yuv420p -c:a aac \"{output}\"");
        progress?.Report(1);
#endif
    }

#if WINDOWS
    static async Task<Windows.Media.Editing.MediaClip> Clip(string path) =>
        await Windows.Media.Editing.MediaClip.CreateFromFileAsync(await Windows.Storage.StorageFile.GetFileFromPathAsync(path));
#else
    static async Task<string> Run(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })
            ?? throw new InvalidOperationException(exe + " not found");
        var o = await p.StandardOutput.ReadToEndAsync();
        var e = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new InvalidOperationException(e.Trim());
        return o;
    }
#endif
}
