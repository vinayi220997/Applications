using System.IO.Compression;
using SkiaSharp;

namespace Ledge.Core;

/// <summary>
/// Real PNG size reduction (PNG has no "quality" setting). Lossless: best of maximum zlib effort and, when the picture
/// has 256 colours or fewer, an exact palette PNG. Lossy: reduce to a palette of up to 256 colours (median cut, with
/// light dithering) and write an 8-bit palette PNG, the same idea as popular PNG shrinkers. The format stays PNG.
/// </summary>
public static class PngOptimizer
{
    public static int ColorsFor(int quality) => quality >= 70 ? 256 : quality >= 50 ? 128 : quality >= 30 ? 64 : 32;

    public static byte[] Lossless(SKBitmap src)
    {
        using var pix = src.PeekPixels();
        byte[] best;
        using (var d = pix.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.AllFilters, 9)))
            best = d.ToArray();
        var exact = ExactPalette(src);
        if (exact != null)
        {
            var pal = WritePalettePng(src.Width, src.Height, exact.Value.Palette, exact.Value.Indices);
            if (pal.Length < best.Length) best = pal;
        }
        return best;
    }

    public static byte[] Quantized(SKBitmap src, int quality)
    {
        var exact = ExactPalette(src);
        if (exact != null) return WritePalettePng(src.Width, src.Height, exact.Value.Palette, exact.Value.Indices);
        var (palette, indices) = Quantize(src, ColorsFor(quality), dither: quality >= 50);
        return WritePalettePng(src.Width, src.Height, palette, indices);
    }

    static SKColor[] Unpremul(SKBitmap src)
    {
        using var u = new SKBitmap(new SKImageInfo(src.Width, src.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var c = new SKCanvas(u)) { c.Clear(SKColors.Transparent); c.DrawBitmap(src, 0, 0); }
        return u.Pixels;
    }

    /// <summary>Palette + indices when the picture uses at most 256 distinct colours; otherwise null.</summary>
    public static (SKColor[] Palette, byte[] Indices)? ExactPalette(SKBitmap src)
    {
        var px = Unpremul(src);
        var map = new Dictionary<uint, byte>();
        var pal = new List<SKColor>();
        var idx = new byte[px.Length];
        for (var i = 0; i < px.Length; i++)
        {
            var c = px[i];
            if (c.Alpha == 0) c = SKColors.Transparent;
            var key = (uint)c;
            if (!map.TryGetValue(key, out var k))
            {
                if (pal.Count == 256) return null;
                k = (byte)pal.Count; map[key] = k; pal.Add(c);
            }
            idx[i] = k;
        }
        return (pal.ToArray(), idx);
    }

    sealed class Box
    {
        public List<int> Keys = new();
        public long Weight;
        public int RangeChannel; public int Range;
    }

    /// <summary>Median cut on a 5-5-5-4 bit RGBA histogram, then nearest-colour mapping with optional Floyd–Steinberg dithering.</summary>
    public static (SKColor[] Palette, byte[] Indices) Quantize(SKBitmap src, int maxColors, bool dither)
    {
        var px = Unpremul(src);
        var hist = new Dictionary<int, long>();
        static int Key(SKColor c) => (c.Red >> 3) << 14 | (c.Green >> 3) << 9 | (c.Blue >> 3) << 4 | (c.Alpha >> 4);
        foreach (var c in px) { var k = Key(c); hist[k] = hist.TryGetValue(k, out var n) ? n + 1 : 1; }
        static int Ch(int key, int ch) => ch switch { 0 => key >> 14 & 31, 1 => key >> 9 & 31, 2 => key >> 4 & 31, _ => (key & 15) * 2 };
        void Measure(Box b)
        {
            b.Range = -1;
            for (var ch = 0; ch < 4; ch++)
            {
                int lo = 99, hi = -1;
                foreach (var k in b.Keys) { var v = Ch(k, ch); if (v < lo) lo = v; if (v > hi) hi = v; }
                if (hi - lo > b.Range) { b.Range = hi - lo; b.RangeChannel = ch; }
            }
        }
        var first = new Box { Keys = hist.Keys.ToList(), Weight = px.Length };
        Measure(first);
        var boxes = new List<Box> { first };
        while (boxes.Count < maxColors)
        {
            var split = boxes.Where(b => b.Keys.Count > 1 && b.Range > 0).OrderByDescending(b => b.Range * Math.Sqrt(b.Weight)).FirstOrDefault();
            if (split == null) break;
            var ch = split.RangeChannel;
            split.Keys.Sort((a, b) => Ch(a, ch).CompareTo(Ch(b, ch)));
            long half = split.Weight / 2, acc = 0; var cut = 0;
            for (; cut < split.Keys.Count - 1; cut++) { acc += hist[split.Keys[cut]]; if (acc >= half) break; }
            var a = new Box { Keys = split.Keys.Take(cut + 1).ToList() };
            var b2 = new Box { Keys = split.Keys.Skip(cut + 1).ToList() };
            if (b2.Keys.Count == 0) break;
            a.Weight = a.Keys.Sum(k => hist[k]); b2.Weight = b2.Keys.Sum(k => hist[k]);
            Measure(a); Measure(b2);
            boxes.Remove(split); boxes.Add(a); boxes.Add(b2);
        }
        // palette = weighted mean of each box's real pixels
        var sums = new double[boxes.Count, 5];
        var boxOf = new Dictionary<int, int>();
        for (var i = 0; i < boxes.Count; i++) foreach (var k in boxes[i].Keys) boxOf[k] = i;
        foreach (var c in px)
        {
            var bi = boxOf[Key(c)];
            sums[bi, 0] += c.Red * (double)c.Alpha; sums[bi, 1] += c.Green * (double)c.Alpha; sums[bi, 2] += c.Blue * (double)c.Alpha;
            sums[bi, 3] += c.Alpha; sums[bi, 4] += 1;
        }
        var pal = new SKColor[boxes.Count];
        for (var i = 0; i < pal.Length; i++)
        {
            var aSum = sums[i, 3]; var n = Math.Max(1, sums[i, 4]);
            var a = (byte)Math.Round(aSum / n);
            pal[i] = aSum <= 0 ? SKColors.Transparent
                : new SKColor((byte)Math.Round(sums[i, 0] / aSum), (byte)Math.Round(sums[i, 1] / aSum), (byte)Math.Round(sums[i, 2] / aSum), a);
        }
        var cache = new Dictionary<int, byte>();
        byte Nearest(int r, int g, int b, int a)
        {
            var key = (r >> 2) << 18 | (g >> 2) << 12 | (b >> 2) << 6 | (a >> 2);
            if (cache.TryGetValue(key, out var hit)) return hit;
            var best = 0; long bd = long.MaxValue;
            for (var i = 0; i < pal.Length; i++)
            {
                var p = pal[i];
                long dr = p.Red - r, dg = p.Green - g, db = p.Blue - b, da = p.Alpha - a;
                var d = 3 * dr * dr + 4 * dg * dg + 2 * db * db + 4 * da * da;
                if (d < bd) { bd = d; best = i; }
            }
            cache[key] = (byte)best;
            return (byte)best;
        }
        int w = src.Width, h = src.Height;
        var idx = new byte[px.Length];
        if (!dither)
        {
            for (var i = 0; i < px.Length; i++) { var c = px[i]; idx[i] = Nearest(c.Red, c.Green, c.Blue, c.Alpha); }
            return (pal, idx);
        }
        var err = new float[2, w + 2, 3];
        const float strength = 0.75f;
        for (var y = 0; y < h; y++)
        {
            var cur = y & 1; var nxt = cur ^ 1;
            for (var x = 0; x < w + 2; x++) { err[nxt, x, 0] = err[nxt, x, 1] = err[nxt, x, 2] = 0; }
            for (var x = 0; x < w; x++)
            {
                var c = px[y * w + x];
                if (c.Alpha < 128) { idx[y * w + x] = Nearest(c.Red, c.Green, c.Blue, c.Alpha); continue; }
                var r = Math.Clamp((int)Math.Round(c.Red + err[cur, x + 1, 0]), 0, 255);
                var g = Math.Clamp((int)Math.Round(c.Green + err[cur, x + 1, 1]), 0, 255);
                var b = Math.Clamp((int)Math.Round(c.Blue + err[cur, x + 1, 2]), 0, 255);
                var k = Nearest(r, g, b, c.Alpha);
                idx[y * w + x] = k;
                var p = pal[k];
                float er = (r - p.Red) * strength, eg = (g - p.Green) * strength, eb = (b - p.Blue) * strength;
                void Add(int row, int xx, float f) { err[row, xx, 0] += er * f; err[row, xx, 1] += eg * f; err[row, xx, 2] += eb * f; }
                Add(cur, x + 2, 7 / 16f); Add(nxt, x, 3 / 16f); Add(nxt, x + 1, 5 / 16f); Add(nxt, x + 2, 1 / 16f);
            }
        }
        return (pal, idx);
    }

    // ------------------------------------------------------------------ PNG writer (palette, 8-bit)

    static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    static uint Crc(byte[] type, byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        void BE(uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
        BE((uint)data.Length); s.Write(t); s.Write(data); BE(Crc(t, data));
    }

    public static byte[] WritePalettePng(int w, int h, SKColor[] palette, byte[] indices)
    {
        // smaller bit depth when the palette allows it
        var depth = palette.Length <= 2 ? 1 : palette.Length <= 4 ? 2 : palette.Length <= 16 ? 4 : 8;
        var perByte = 8 / depth;
        var rowBytes = (w + perByte - 1) / perByte;
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var ihdr = new byte[13];
        ihdr[0] = (byte)(w >> 24); ihdr[1] = (byte)(w >> 16); ihdr[2] = (byte)(w >> 8); ihdr[3] = (byte)w;
        ihdr[4] = (byte)(h >> 24); ihdr[5] = (byte)(h >> 16); ihdr[6] = (byte)(h >> 8); ihdr[7] = (byte)h;
        ihdr[8] = (byte)depth; ihdr[9] = 3; // palette
        Chunk(ms, "IHDR", ihdr);
        Chunk(ms, "PLTE", palette.SelectMany(c => new[] { c.Red, c.Green, c.Blue }).ToArray());
        var lastOpaque = Array.FindLastIndex(palette, c => c.Alpha < 255);
        if (lastOpaque >= 0) Chunk(ms, "tRNS", palette.Take(lastOpaque + 1).Select(c => c.Alpha).ToArray());
        var raw = new byte[(rowBytes + 1) * h];
        for (var y = 0; y < h; y++)
        {
            var o = y * (rowBytes + 1);
            raw[o] = 0; // filter: none (best for palette images)
            for (var x = 0; x < w; x++)
            {
                var v = indices[y * w + x];
                if (depth == 8) raw[o + 1 + x] = v;
                else raw[o + 1 + x / perByte] |= (byte)(v << (8 - depth * (x % perByte + 1)));
            }
        }
        using (var z = new MemoryStream())
        {
            using (var zs = new ZLibStream(z, CompressionLevel.SmallestSize, leaveOpen: true)) zs.Write(raw);
            Chunk(ms, "IDAT", z.ToArray());
        }
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }
}
