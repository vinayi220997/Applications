namespace Ledge.Core;

// =====================================================================================================
//  Screen recording: options, the clock that skips pauses, sizes and bit rates, BGRA → NV12 for the
//  H.264 encoder, and the audio mixer for microphone + device sound. The Windows pipeline lives in the app.
// =====================================================================================================

public enum RecordQuality { Low, Medium, High }
public enum RecordResolution { Original, P1080, P720, P480 }

public sealed class RecordingOptions
{
    public int Fps { get; set; } = 30;
    public RecordQuality Quality { get; set; } = RecordQuality.Medium;
    public RecordResolution Resolution { get; set; } = RecordResolution.Original;
    public bool Microphone { get; set; }
    public bool DeviceAudio { get; set; } = true;
    /// <summary>0–200 %.</summary>
    public int MicVolume { get; set; } = 100;
    public int DeviceVolume { get; set; } = 100;
    public bool ShowIndicator { get; set; } = true;
    public bool ShowCursor { get; set; } = true;
    public bool Countdown { get; set; } = true;
    public bool ShowPreview { get; set; } = true;
    /// <summary>Empty = Videos\Ledge Recordings.</summary>
    public string Folder { get; set; } = "";

    public static readonly int[] FpsChoices = { 15, 24, 30, 60 };

    public void Normalize()
    {
        if (!FpsChoices.Contains(Fps)) Fps = 30;
        MicVolume = Math.Clamp(MicVolume, 0, 200);
        DeviceVolume = Math.Clamp(DeviceVolume, 0, 200);
        Folder = (Folder ?? "").Trim();
    }

    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) is { Length: > 0 } p ? p : AppPaths.DataDir, "Ledge Recordings");
    public string FolderOrDefault => Folder.Length > 0 ? Folder : DefaultFolder;
}

/// <summary>Recorded time: runs while recording, stands still while paused.</summary>
public sealed class RecordingClock
{
    readonly IClock _clock;
    DateTime? _runningSince;
    TimeSpan _before;
    public RecordingClock(IClock? clock = null) => _clock = clock ?? SystemClock.Instance;

    public bool Started { get; private set; }
    public bool Paused => Started && _runningSince == null;
    public TimeSpan Elapsed => _before + (_runningSince is { } s ? _clock.Now - s : TimeSpan.Zero);

    public void Start() { Started = true; _before = TimeSpan.Zero; _runningSince = _clock.Now; }
    public void Pause() { if (_runningSince is { } s) { _before += _clock.Now - s; _runningSince = null; } }
    public void Resume() { if (Started && _runningSince == null) _runningSince = _clock.Now; }
    public void Stop() { Pause(); Started = false; }

    public static string Format(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
}

public sealed record RecordingFile(string Path, DateTime Time, long Bytes);

public static class RecordingMath
{
    /// <summary>Output size for a captured area: scaled down to fit the chosen height (never up), both sides even (H.264 needs that).</summary>
    public static (int W, int H) OutputSize(int w, int h, RecordResolution r)
    {
        var maxH = r switch { RecordResolution.P1080 => 1080, RecordResolution.P720 => 720, RecordResolution.P480 => 480, _ => int.MaxValue };
        double k = h > maxH ? maxH / (double)h : 1;
        int ow = (int)Math.Round(w * k), oh = (int)Math.Round(h * k);
        return (Math.Max(2, ow & ~1), Math.Max(2, oh & ~1));
    }

    /// <summary>H.264 bit rate (bits/s) for a size, frame rate and quality: about 0.05 / 0.1 / 0.18 bits per pixel per frame.</summary>
    public static uint Bitrate(int w, int h, int fps, RecordQuality q)
    {
        var bpp = q switch { RecordQuality.Low => 0.05, RecordQuality.High => 0.18, _ => 0.1 };
        return (uint)Math.Clamp(w * (double)h * fps * bpp, 500_000, 60_000_000);
    }

    public static string NewPath(string folder, DateTime now)
    {
        Directory.CreateDirectory(folder);
        var stem = $"Recording {now:yyyy-MM-dd HHmmss}";
        var p = Path.Combine(folder, stem + ".mp4");
        for (var i = 2; File.Exists(p); i++) p = Path.Combine(folder, $"{stem} ({i}).mp4");
        return p;
    }

    public static List<RecordingFile> List(string folder)
    {
        if (!Directory.Exists(folder)) return new();
        return new DirectoryInfo(folder).EnumerateFiles("*.mp4").OrderByDescending(f => f.LastWriteTime)
            .Select(f => new RecordingFile(f.FullName, f.LastWriteTime, f.Length)).ToList();
    }

    /// <summary>BGRA (top-down, <paramref name="stride"/> bytes per row) to NV12: full Y plane, then interleaved U/V at half size.
    /// BT.601 limited range, as Windows' H.264 encoder expects. Width and height must be even.</summary>
    public static void BgraToNv12(ReadOnlySpan<byte> bgra, int w, int h, int stride, Span<byte> nv12)
    {
        if ((w & 1) != 0 || (h & 1) != 0) throw new ArgumentException("Width and height must be even.");
        if (nv12.Length < w * h * 3 / 2) throw new ArgumentException("NV12 buffer too small.");
        for (var y = 0; y < h; y++)
        {
            var row = bgra.Slice(y * stride, w * 4);
            var yRow = nv12.Slice(y * w, w);
            for (var x = 0; x < w; x++)
            {
                int b = row[x * 4], g = row[x * 4 + 1], r = row[x * 4 + 2];
                yRow[x] = (byte)(((66 * r + 129 * g + 25 * b + 128) >> 8) + 16);
            }
        }
        var uv = nv12.Slice(w * h);
        for (var y = 0; y < h; y += 2)
        {
            var r0 = bgra.Slice(y * stride, w * 4); var r1 = bgra.Slice((y + 1) * stride, w * 4);
            var uvRow = uv.Slice(y / 2 * w, w);
            for (var x = 0; x < w; x += 2)
            {
                int b = r0[x * 4] + r0[x * 4 + 4] + r1[x * 4] + r1[x * 4 + 4];
                int g = r0[x * 4 + 1] + r0[x * 4 + 5] + r1[x * 4 + 1] + r1[x * 4 + 5];
                int r = r0[x * 4 + 2] + r0[x * 4 + 6] + r1[x * 4 + 2] + r1[x * 4 + 6];
                b = (b + 2) >> 2; g = (g + 2) >> 2; r = (r + 2) >> 2;
                uvRow[x] = (byte)(((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128);
                uvRow[x + 1] = (byte)(((112 * r - 94 * g - 18 * b + 128) >> 8) + 128);
            }
        }
    }
}

/// <summary>Turns one audio source (any rate, any channel count, float or 16-bit) into 48 kHz stereo float, keeping
/// the resampling position between buffers.</summary>
public sealed class AudioConverter
{
    public const int Rate = 48000;
    readonly int _rate, _channels;
    readonly bool _float;
    readonly int _bits;
    double _pos;            // position in the input, in frames, relative to the start of the next buffer
    float _lastL, _lastR;   // last frame of the previous buffer (for interpolation across buffers)
    bool _haveLast;

    public AudioConverter(int sampleRate, int channels, bool isFloat, int bitsPerSample)
    {
        _rate = sampleRate; _channels = Math.Max(1, channels); _float = isFloat; _bits = bitsPerSample;
        if (!isFloat && bitsPerSample is not (16 or 24 or 32)) throw new ArgumentException("Unsupported audio format.");
    }

    float Sample(ReadOnlySpan<byte> data, int frame, int ch)
    {
        ch = Math.Min(ch, _channels - 1);
        if (_float) return BitConverter.ToSingle(data.Slice((frame * _channels + ch) * 4, 4));
        return _bits switch
        {
            16 => BitConverter.ToInt16(data.Slice((frame * _channels + ch) * 2, 2)) / 32768f,
            24 => ((data[(frame * _channels + ch) * 3] << 8 | data[(frame * _channels + ch) * 3 + 1] << 16 | data[(frame * _channels + ch) * 3 + 2] << 24) >> 8) / 8388608f,
            _ => BitConverter.ToInt32(data.Slice((frame * _channels + ch) * 4, 4)) / 2147483648f,
        };
    }

    (float L, float R) Frame(ReadOnlySpan<byte> data, int i) => i < 0 ? (_lastL, _lastR) : (Sample(data, i, 0), Sample(data, i, _channels > 1 ? 1 : 0));

    /// <summary>Appends the converted stereo frames (L, R, L, R…) to <paramref name="output"/>.</summary>
    public void Convert(ReadOnlySpan<byte> data, List<float> output)
    {
        var bytesPerFrame = _channels * (_float ? 4 : _bits / 8);
        var frames = data.Length / bytesPerFrame;
        if (frames == 0) return;
        if (_rate == Rate)
        {
            for (var i = 0; i < frames; i++) { var (l, r) = Frame(data, i); output.Add(l); output.Add(r); }
        }
        else
        {
            var step = _rate / (double)Rate;
            var start = _haveLast ? -1 : 0;
            while (_pos < frames - 1)
            {
                var i0 = (int)Math.Floor(_pos);
                if (i0 < start) { _pos = start; continue; }
                var t = (float)(_pos - i0);
                var (l0, r0) = Frame(data, i0); var (l1, r1) = Frame(data, i0 + 1);
                output.Add(l0 + (l1 - l0) * t); output.Add(r0 + (r1 - r0) * t);
                _pos += step;
            }
            _pos -= frames;   // next buffer starts at frame 0; frame -1 is this buffer's last
        }
        (_lastL, _lastR) = Frame(data, frames - 1);
        _haveLast = true;
    }
}

/// <summary>Mixes microphone and device sound (48 kHz stereo float) into 16-bit PCM blocks; a source with nothing
/// ready adds silence, so sound stays in step with the picture.</summary>
public sealed class AudioMixer
{
    readonly object _gate = new();
    readonly Queue<float>[] _inputs;
    readonly float[] _gains;
    /// <summary>At most this many seconds wait in each input (older sound is dropped so a slow encoder can't drift forever).</summary>
    public double MaxSeconds { get; set; } = 2;

    public AudioMixer(int inputs = 2)
    {
        _inputs = Enumerable.Range(0, inputs).Select(_ => new Queue<float>()).ToArray();
        _gains = Enumerable.Repeat(1f, inputs).ToArray();
    }

    public void SetGain(int input, float gain) { lock (_gate) _gains[input] = gain; }

    public void Write(int input, IReadOnlyList<float> stereo)
    {
        lock (_gate)
        {
            var q = _inputs[input];
            foreach (var s in stereo) q.Enqueue(s);
            var max = (int)(MaxSeconds * AudioConverter.Rate * 2);
            while (q.Count > max) { q.Dequeue(); q.Dequeue(); }
        }
    }

    public void Clear() { lock (_gate) foreach (var q in _inputs) q.Clear(); }

    public int Buffered(int input) { lock (_gate) return _inputs[input].Count / 2; }

    /// <summary><paramref name="frames"/> stereo frames as 16-bit little-endian PCM.</summary>
    public byte[] Read(int frames)
    {
        var bytes = new byte[frames * 4];
        lock (_gate)
        {
            for (var i = 0; i < frames * 2; i++)
            {
                float sum = 0;
                for (var k = 0; k < _inputs.Length; k++)
                    if (_inputs[k].Count > 0) sum += _inputs[k].Dequeue() * _gains[k];
                var v = (short)Math.Round(Math.Clamp(sum, -1f, 1f) * 32767);
                bytes[i * 2] = (byte)v; bytes[i * 2 + 1] = (byte)(v >> 8);
            }
        }
        return bytes;
    }
}
