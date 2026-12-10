#if WINDOWS
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Ledge.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using SkiaSharp;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace Ledge.App.Platform;

/// <summary>Screen recording with Windows' own parts: GDI copies the screen area each frame (with the pointer drawn in),
/// frames are turned into NV12 and handed with the mixed sound (WASAPI microphone + WASAPI loopback for device audio)
/// to Windows' media transcoder, which encodes H.264 + AAC into an MP4 (on the GPU where Windows can).</summary>
public sealed class WindowsRecorder : IScreenRecorder
{
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, uint step, IntPtr brush, uint flags);
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT pt; }
    [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    const uint SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    readonly RecordingClock _clock = new();
    RecordRequest? _req;
    int _w, _h, _fps;
    readonly BlockingCollection<(byte[] Nv12, TimeSpan Ts)> _frames = new(new ConcurrentQueue<(byte[], TimeSpan)>(), 6);
    readonly AudioMixer _mixer = new();
    WasapiCapture? _mic;
    WasapiLoopbackCapture? _loop;
    AudioConverter? _micConv, _loopConv;
    bool _audio;
    TimeSpan _audioTs;
    volatile bool _stopping;
    Thread? _captureThread;
    Task? _transcode;
    Windows.Storage.Streams.IRandomAccessStream? _stream;
    readonly ManualResetEventSlim _running = new(true);
    readonly object _frameGate = new();
    SKBitmap? _last;
    string? _failure;
    long _framesWritten;
    /// <summary>Frames handed to the encoder so far.</summary>
    public long FramesWritten => Interlocked.Read(ref _framesWritten);

    public event Action<string>? Failed;
    public TimeSpan Elapsed => _clock.Elapsed;
    public bool Paused => _clock.Paused;
    public string AudioNote { get; private set; } = "";
    public SKBitmap? LastFrame { get { lock (_frameGate) return _last?.Copy(); } }

    public async Task StartAsync(RecordRequest r)
    {
        _req = r;
        var o = r.Options;
        (_w, _h) = RecordingMath.OutputSize(r.Area.Width, r.Area.Height, o.Resolution);
        _fps = o.Fps;

        // sound first, so we know whether there is an audio track
        var notes = new List<string>();
        if (o.Microphone)
        {
            try
            {
                _mic = new WasapiCapture(WasapiCapture.GetDefaultCaptureDevice(), true, 20);
                _micConv = Converter(_mic.WaveFormat);
                _mic.DataAvailable += (_, e) => Feed(0, _micConv, e);
                _mixer.SetGain(0, o.MicVolume / 100f);
            }
            catch (Exception ex) { notes.Add("Microphone: " + Explain(ex)); _mic?.Dispose(); _mic = null; }
        }
        if (o.DeviceAudio)
        {
            try
            {
                _loop = new WasapiLoopbackCapture();
                _loopConv = Converter(_loop.WaveFormat);
                _loop.DataAvailable += (_, e) => Feed(1, _loopConv, e);
                _mixer.SetGain(1, o.DeviceVolume / 100f);
            }
            catch (Exception ex) { notes.Add("Device audio: " + Explain(ex)); _loop?.Dispose(); _loop = null; }
        }
        AudioNote = string.Join(" • ", notes);
        _audio = _mic != null || _loop != null;

        // the encoder: NV12 frames (+ 48 kHz 16-bit stereo PCM) in, H.264 (+ AAC) MP4 out
        var vprops = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Nv12, (uint)_w, (uint)_h);
        vprops.FrameRate.Numerator = (uint)_fps; vprops.FrameRate.Denominator = 1;
        vprops.PixelAspectRatio.Numerator = 1; vprops.PixelAspectRatio.Denominator = 1;
        var vd = new VideoStreamDescriptor(vprops);
        var mss = _audio ? new MediaStreamSource(vd, new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(AudioConverter.Rate, 2, 16))) : new MediaStreamSource(vd);
        mss.BufferTime = TimeSpan.Zero;
        mss.CanSeek = false;
        mss.Starting += (_, e) => e.Request.SetActualStartPosition(TimeSpan.Zero);
        mss.SampleRequested += OnSampleRequested;

        var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        profile.Video.Width = (uint)_w; profile.Video.Height = (uint)_h;
        profile.Video.Bitrate = RecordingMath.Bitrate(_w, _h, _fps, o.Quality);
        profile.Video.FrameRate.Numerator = (uint)_fps; profile.Video.FrameRate.Denominator = 1;
        profile.Video.PixelAspectRatio.Numerator = 1; profile.Video.PixelAspectRatio.Denominator = 1;
        profile.Audio = _audio ? AudioEncodingProperties.CreateAac(AudioConverter.Rate, 2, 192000) : null;

        var folder = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(r.OutputPath)!);
        var file = await folder.CreateFileAsync(Path.GetFileName(r.OutputPath), CreationCollisionOption.ReplaceExisting);
        _stream = await file.OpenAsync(FileAccessMode.ReadWrite);
        var transcoder = new MediaTranscoder { HardwareAccelerationEnabled = true };
        var prep = await transcoder.PrepareMediaStreamSourceTranscodeAsync(mss, _stream, profile);
        if (!prep.CanTranscode)
        {
            _stream.Dispose();
            throw new InvalidOperationException("Windows can't encode this video (" + prep.FailureReason + ").");
        }

        _clock.Start();
        _mic?.StartRecording();
        _loop?.StartRecording();
        _captureThread = new Thread(CaptureLoop) { IsBackground = true, Name = "Ledge recording", Priority = ThreadPriority.AboveNormal };
        _captureThread.Start();
        _transcode = prep.TranscodeAsync().AsTask().ContinueWith(t =>
        {
            var err = t.Exception?.GetBaseException();   // always read, so it is never an "unobserved" error
            if (err != null) Log.Info("recording encoder: " + err.Message);
            if (t.IsFaulted && !_stopping) Fail("Recording stopped: " + err?.Message);
        });
    }

    static string Explain(Exception ex) => ex is UnauthorizedAccessException || ex.HResult == unchecked((int)0x80070005)
        ? "turned off in Windows privacy settings" : ex is COMException ? "no device found" : ex.Message;

    static AudioConverter Converter(WaveFormat f)
    {
        var isFloat = f.Encoding == WaveFormatEncoding.IeeeFloat || (f is WaveFormatExtensible x && x.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        return new AudioConverter(f.SampleRate, f.Channels, isFloat, f.BitsPerSample);
    }

    void Feed(int input, AudioConverter? conv, WaveInEventArgs e)
    {
        if (conv == null || _clock.Paused || _stopping) return;
        var buf = new List<float>(e.BytesRecorded / 2);
        conv.Convert(e.Buffer.AsSpan(0, e.BytesRecorded), buf);
        _mixer.Write(input, buf);
    }

    void CaptureLoop()
    {
        var a = _req!.Area;
        var o = _req.Options;
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen);
        var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = _w, biHeight = -_h, biPlanes = 1, biBitCount = 32 };
        var dib = CreateDIBSection(screen, ref bi, 0, out var bits, IntPtr.Zero, 0);
        var old = SelectObject(mem, dib);
        double kx = _w / (double)a.Width, ky = _h / (double)a.Height;
        if (_w != a.Width || _req.Window != IntPtr.Zero) SetStretchBltMode(mem, 4 /* HALFTONE */);
        var win = _req.Window;
        IntPtr wMem = win != IntPtr.Zero ? CreateCompatibleDC(screen) : IntPtr.Zero, wBmp = IntPtr.Zero, wOld = IntPtr.Zero;
        int wBmpW = 0, wBmpH = 0;
        byte[]? lastNv12 = null;
        var frameLen = TimeSpan.FromSeconds(1.0 / _fps);
        long index = 0;
        var lastThumb = TimeSpan.FromSeconds(-10);   // not MinValue: "now - MinValue" overflows (3.0 fix: every recording stopped at its first frame)
        try
        {
            while (!_stopping)
            {
                if (_clock.Paused) { Thread.Sleep(20); continue; }
                var due = TimeSpan.FromTicks(frameLen.Ticks * index);
                var now = _clock.Elapsed;
                if (now < due) { Thread.Sleep(Math.Max(1, (int)(due - now).TotalMilliseconds)); continue; }
                if (now - due > frameLen * 3) index = (long)(now.Ticks / frameLen.Ticks);   // fell behind: skip ahead
                bool ok;
                if (win != IntPtr.Zero)
                {
                    if (!IsWindow(win)) { Fail("The window being recorded was closed, so the recording stopped. The video so far is saved."); break; }
                    if (IsIconic(win) || !GetWindowRect(win, out var wr) || wr.Right <= wr.Left || wr.Bottom <= wr.Top)
                    {   // minimized: Windows doesn't draw it, so the last picture stays
                        if (lastNv12 != null) _frames.TryAdd((lastNv12, TimeSpan.FromTicks(frameLen.Ticks * index)), 200);
                        index++; continue;
                    }
                    int ww = wr.Right - wr.Left, wh = wr.Bottom - wr.Top;
                    if (ww != wBmpW || wh != wBmpH)
                    {
                        if (wBmp != IntPtr.Zero) { SelectObject(wMem, wOld); DeleteObject(wBmp); }
                        wBmp = CreateCompatibleBitmap(screen, ww, wh); wOld = SelectObject(wMem, wBmp); wBmpW = ww; wBmpH = wh;
                    }
                    if (DwmGetWindowAttribute(win, 9 /* EXTENDED_FRAME_BOUNDS */, out var fr, Marshal.SizeOf<RECT>()) != 0) fr = wr;
                    int fx = Math.Clamp(fr.Left - wr.Left, 0, ww - 1), fy = Math.Clamp(fr.Top - wr.Top, 0, wh - 1);
                    int fw = Math.Clamp(fr.Right - fr.Left, 1, ww - fx), fh = Math.Clamp(fr.Bottom - fr.Top, 1, wh - fy);
                    ok = PrintWindow(win, wMem, 2 /* PW_RENDERFULLCONTENT */)
                         && StretchBlt(mem, 0, 0, _w, _h, wMem, fx, fy, fw, fh, SRCCOPY);
                    if (!ok) { Thread.Sleep(5); continue; }
                    if (o.ShowCursor) DrawCursor(mem, fr.Left, fr.Top, _w / (double)fw, _h / (double)fh);
                }
                else
                {
                    ok = _w == a.Width && _h == a.Height
                        ? BitBlt(mem, 0, 0, _w, _h, screen, a.X, a.Y, SRCCOPY | CAPTUREBLT)
                        : StretchBlt(mem, 0, 0, _w, _h, screen, a.X, a.Y, a.Width, a.Height, SRCCOPY | CAPTUREBLT);
                    if (!ok) { Thread.Sleep(5); continue; }
                    if (o.ShowCursor) DrawCursor(mem, a.X, a.Y, kx, ky);
                }
                var nv12 = new byte[_w * _h * 3 / 2];
                unsafe
                {
                    var src = new ReadOnlySpan<byte>((void*)bits, _w * _h * 4);
                    RecordingMath.BgraToNv12(src, _w, _h, _w * 4, nv12);
                    if (now - lastThumb > TimeSpan.FromSeconds(1))
                    {
                        lastThumb = now;
                        var thumb = new SKBitmap(new SKImageInfo(_w, _h, SKColorType.Bgra8888, SKAlphaType.Opaque));
                        src.CopyTo(new Span<byte>((void*)thumb.GetPixels(), _w * _h * 4));
                        lock (_frameGate) { _last?.Dispose(); _last = thumb; }
                    }
                }
                lastNv12 = nv12;
                if (_frames.TryAdd((nv12, TimeSpan.FromTicks(frameLen.Ticks * index)), 200)) Interlocked.Increment(ref _framesWritten);   // false: the encoder is behind, drop this frame
                index++;
            }
        }
        catch (Exception ex) { Fail("Recording stopped: " + ex.Message); }
        finally
        {
            SelectObject(mem, old); DeleteObject(dib); DeleteDC(mem);
            if (wMem != IntPtr.Zero) { if (wBmp != IntPtr.Zero) { SelectObject(wMem, wOld); DeleteObject(wBmp); } DeleteDC(wMem); }
            ReleaseDC(IntPtr.Zero, screen);
            _frames.CompleteAdding();
        }
    }

    static void DrawCursor(IntPtr dc, int ax, int ay, double kx, double ky)
    {
        var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        if (!GetCursorInfo(ref ci) || (ci.flags & 1) == 0 || ci.hCursor == IntPtr.Zero) return;
        int hx = 0, hy = 0;
        if (GetIconInfo(ci.hCursor, out var ii))
        {
            hx = ii.xHotspot; hy = ii.yHotspot;
            if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
            if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
        }
        DrawIconEx(dc, (int)((ci.pt.X - ax) * kx) - hx, (int)((ci.pt.Y - ay) * ky) - hy, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3 /* DI_NORMAL */);
    }

    void OnSampleRequested(MediaStreamSource sender, MediaStreamSourceSampleRequestedEventArgs args)
    {
        try
        {
            if (args.Request.StreamDescriptor is VideoStreamDescriptor)
            {
                // waits for the next frame; null = end of the video stream
                if (_frames.TryTake(out var f, Timeout.Infinite))
                {
                    var s = MediaStreamSample.CreateFromBuffer(f.Nv12.AsBuffer(), f.Ts);
                    s.Duration = TimeSpan.FromSeconds(1.0 / _fps);
                    args.Request.Sample = s;
                }
                else args.Request.Sample = null;
            }
            else
            {
                // sound in 20 ms blocks, paced by the recorded time (so pauses leave no gap and silence is filled in)
                var block = TimeSpan.FromMilliseconds(20);
                while (!_stopping && _clock.Elapsed < _audioTs + block) Thread.Sleep(5);
                if (_stopping && _audioTs >= _clock.Elapsed) { args.Request.Sample = null; return; }
                var pcm = _mixer.Read(AudioConverter.Rate / 50);
                var s = MediaStreamSample.CreateFromBuffer(pcm.AsBuffer(), _audioTs);
                s.Duration = block;
                _audioTs += block;
                args.Request.Sample = s;
            }
        }
        catch (Exception ex) { args.Request.Sample = null; Fail("Recording stopped: " + ex.Message); }
    }

    void Fail(string message)
    {
        if (_failure != null) return;
        _failure = message;
        Log.Info("recording: " + message);
        _stopping = true;
        Failed?.Invoke(message);
    }

    public void Pause() { if (!_clock.Paused) _clock.Pause(); }
    public void Resume() { if (_clock.Paused) { _mixer.Clear(); _clock.Resume(); } }

    public async Task StopAsync()
    {
        _clock.Stop();
        _stopping = true;
        try { _mic?.StopRecording(); } catch { }
        try { _loop?.StopRecording(); } catch { }
        _captureThread?.Join(3000);
        if (_transcode != null) await Task.WhenAny(_transcode, Task.Delay(30000));
        _stream?.Dispose(); _stream = null;
        if (_failure != null && FramesWritten == 0)
        {   // nothing was recorded: don't leave a broken file that no player can open
            try { if (File.Exists(_req!.OutputPath)) File.Delete(_req.OutputPath); } catch { }
            throw new InvalidOperationException(_failure);
        }
        if (_failure != null && !File.Exists(_req!.OutputPath)) throw new InvalidOperationException(_failure);
    }

    public void Dispose()
    {
        _stopping = true;
        _mic?.Dispose(); _loop?.Dispose();
        _stream?.Dispose();
        lock (_frameGate) { _last?.Dispose(); _last = null; }
    }
}
#endif
