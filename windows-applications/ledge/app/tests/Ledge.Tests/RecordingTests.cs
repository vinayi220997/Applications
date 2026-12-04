using Ledge.Core;

namespace Ledge.Tests;

public class RecordingTests : TempDirTest
{
    [Fact]
    public void Clock_skips_pauses()
    {
        var fc = new FakeClock();
        var c = new RecordingClock(fc);
        c.Start(); fc.Advance(TimeSpan.FromSeconds(10));
        c.Pause(); fc.Advance(TimeSpan.FromSeconds(30));
        Assert.True(c.Paused); Assert.Equal(TimeSpan.FromSeconds(10), c.Elapsed);
        c.Pause(); c.Resume(); fc.Advance(TimeSpan.FromSeconds(5)); c.Resume();
        Assert.Equal(TimeSpan.FromSeconds(15), c.Elapsed);
        c.Stop(); fc.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(TimeSpan.FromSeconds(15), c.Elapsed); Assert.False(c.Started);
        Assert.Equal("0:15", RecordingClock.Format(c.Elapsed));
        Assert.Equal("1:02:03", RecordingClock.Format(new TimeSpan(1, 2, 3)));
    }

    [Theory]
    [InlineData(1920, 1080, RecordResolution.Original, 1920, 1080)]
    [InlineData(2560, 1440, RecordResolution.P1080, 1920, 1080)]
    [InlineData(3840, 2160, RecordResolution.P720, 1280, 720)]
    [InlineData(801, 451, RecordResolution.P1080, 800, 450)]
    [InlineData(1001, 601, RecordResolution.P480, 798, 480)]
    public void Output_size_fits_and_is_even(int w, int h, RecordResolution r, int ew, int eh) => Assert.Equal((ew, eh), RecordingMath.OutputSize(w, h, r));

    [Fact]
    public void Bitrate_follows_size_fps_and_quality()
    {
        Assert.Equal(6_220_800u, RecordingMath.Bitrate(1920, 1080, 30, RecordQuality.Medium));
        Assert.True(RecordingMath.Bitrate(1920, 1080, 30, RecordQuality.High) > RecordingMath.Bitrate(1920, 1080, 30, RecordQuality.Medium));
        Assert.Equal(500_000u, RecordingMath.Bitrate(100, 100, 15, RecordQuality.Low));
    }

    [Fact]
    public void Paths_never_overwrite_and_list_newest_first()
    {
        var now = new DateTime(2026, 12, 4, 18, 0, 0);
        var a = RecordingMath.NewPath(Dir, now);
        Assert.Equal("Recording 2026-12-04 180000.mp4", Path.GetFileName(a));
        File.WriteAllText(a, "x"); File.SetLastWriteTime(a, now);
        var b = RecordingMath.NewPath(Dir, now);
        Assert.EndsWith("(2).mp4", b);
        File.WriteAllText(b, "xx"); File.SetLastWriteTime(b, now.AddMinutes(1));
        File.WriteAllText(P("other.txt"), "");
        Assert.Equal(new[] { b, a }, RecordingMath.List(Dir).Select(f => f.Path));
    }

    [Fact]
    public void Nv12_conversion_matches_bt601()
    {
        // 2×2 blocks: white, black, red, blue
        int w = 4, h = 2;
        var bgra = new byte[w * h * 4];
        void Px(int x, int y, byte r, byte g, byte b) { var i = (y * w + x) * 4; bgra[i] = b; bgra[i + 1] = g; bgra[i + 2] = r; bgra[i + 3] = 255; }
        for (var y = 0; y < 2; y++) { Px(0, y, 255, 255, 255); Px(1, y, 255, 255, 255); Px(2, y, 255, 0, 0); Px(3, y, 255, 0, 0); }
        var nv = new byte[w * h * 3 / 2];
        RecordingMath.BgraToNv12(bgra, w, h, w * 4, nv);
        Assert.InRange(nv[0], 234, 236);          // white Y = 235
        Assert.InRange(nv[2], 81, 82);            // red Y ≈ 81
        Assert.InRange(nv[w * h], 127, 129);      // white U, V = 128
        Assert.InRange(nv[w * h + 1], 127, 129);
        Assert.InRange(nv[w * h + 2], 89, 91);    // red U ≈ 90
        Assert.InRange(nv[w * h + 3], 239, 241);  // red V ≈ 240
        Assert.Throws<ArgumentException>(() => RecordingMath.BgraToNv12(new byte[12], 3, 1, 12, new byte[10]));
    }

    [Fact]
    public void Converter_handles_float_16bit_mono_and_resampling()
    {
        // 48 kHz float stereo passes through
        var c = new AudioConverter(48000, 2, true, 32);
        var data = new byte[8 * 2];
        BitConverter.GetBytes(0.5f).CopyTo(data, 0); BitConverter.GetBytes(-0.25f).CopyTo(data, 4);
        BitConverter.GetBytes(0.1f).CopyTo(data, 8); BitConverter.GetBytes(0.2f).CopyTo(data, 12);
        var outp = new List<float>();
        c.Convert(data, outp);
        Assert.Equal(new[] { 0.5f, -0.25f, 0.1f, 0.2f }, outp);
        // 16-bit mono goes to both sides
        var m = new AudioConverter(48000, 1, false, 16);
        outp.Clear(); m.Convert(BitConverter.GetBytes((short)16384), outp);
        Assert.Equal(new[] { 0.5f, 0.5f }, outp);
        // 44.1 kHz → 48 kHz: one second in gives one second out (±1 frame), across many small buffers, with no jumps
        var r = new AudioConverter(44100, 2, true, 32);
        outp.Clear();
        for (var block = 0; block < 100; block++)
        {
            var buf = new byte[441 * 8];
            for (var i = 0; i < 441; i++)
            {
                var v = (float)Math.Sin(2 * Math.PI * 440 * (block * 441 + i) / 44100.0);
                BitConverter.GetBytes(v).CopyTo(buf, i * 8); BitConverter.GetBytes(v).CopyTo(buf, i * 8 + 4);
            }
            r.Convert(buf, outp);
        }
        Assert.InRange(outp.Count / 2, 47998, 48001);
        for (var i = 2; i < outp.Count; i += 2) Assert.True(Math.Abs(outp[i] - outp[i - 2]) < 0.07, $"jump at {i / 2}");
    }

    [Fact]
    public void Mixer_adds_sources_fills_silence_and_clips()
    {
        var m = new AudioMixer();
        m.Write(0, new[] { 0.5f, 0.5f, 0.25f, 0.25f });
        m.Write(1, new[] { 0.25f, -0.5f });
        m.SetGain(1, 2);
        var pcm = m.Read(3);
        short S(int i) => BitConverter.ToInt16(pcm, i * 2);
        Assert.Equal(new short[] { 32767, -16384, 8192, 8192, 0, 0 }, Enumerable.Range(0, 6).Select(S));
        Assert.Equal(0, m.Buffered(0));
        m.MaxSeconds = 0.001;   // 48 frames
        m.Write(0, new float[200]);
        Assert.Equal(48, m.Buffered(0));
        m.Clear();
        Assert.Equal(0, m.Buffered(0));
    }

    [Fact]
    public void Options_normalize()
    {
        var o = new RecordingOptions { Fps = 50, MicVolume = 500, Folder = " " };
        o.Normalize();
        Assert.Equal((30, 200, ""), (o.Fps, o.MicVolume, o.Folder));
        Assert.EndsWith("Ledge Recordings", o.FolderOrDefault);
    }
}
