using SkiaSharp;

namespace Ledge.Core;

/// <summary>Plain RGBA pixels (straight, not premultiplied alpha) read from or written to a Skia bitmap.</summary>
public static class PixelBuf
{
    /// <summary>The bitmap's pixels as RGBA bytes, 4 per pixel, straight alpha.</summary>
    public static byte[] Rgba(SKBitmap bmp)
    {
        var info = new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var bytes = new byte[info.BytesSize];
        var hnd = System.Runtime.InteropServices.GCHandle.Alloc(bytes, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            var ptr = hnd.AddrOfPinnedObject();
            using var pm = bmp.PeekPixels();
            if (pm == null || !pm.ReadPixels(info, ptr, info.RowBytes, 0, 0))
            {
                // a few odd formats can't be read directly: draw onto a canvas instead
                using var tmp = new SKBitmap(info);
                using (var c = new SKCanvas(tmp)) { c.Clear(SKColors.Transparent); c.DrawBitmap(bmp, 0, 0); }
                using var tp = tmp.PeekPixels();
                tp.ReadPixels(info, ptr, info.RowBytes, 0, 0);
            }
        }
        finally { hnd.Free(); }
        return bytes;
    }

    /// <summary>A new premultiplied RGBA bitmap made from straight RGBA bytes.</summary>
    public static SKBitmap FromRgba(byte[] rgba, int w, int h)
    {
        var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var hnd = System.Runtime.InteropServices.GCHandle.Alloc(rgba, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            using var pm = new SKPixmap(info, hnd.AddrOfPinnedObject(), info.RowBytes);
            pm.ReadPixels(bmp.Info, bmp.GetPixels(), bmp.RowBytes, 0, 0);
        }
        finally { hnd.Free(); }
        return bmp;
    }

    /// <summary>Scales a bitmap (high quality) to w×h, returning a new RGBA bitmap.</summary>
    public static SKBitmap Scale(SKBitmap src, int w, int h)
    {
        var dst = new SKBitmap(new SKImageInfo(Math.Max(1, w), Math.Max(1, h), SKColorType.Rgba8888, SKAlphaType.Premul));
        using var c = new SKCanvas(dst);
        c.Clear(SKColors.Transparent);
        using var p = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        c.DrawBitmap(src, SKRect.Create(0, 0, dst.Width, dst.Height), p);
        return dst;
    }

    /// <summary>Sums over a (2r+1)² box, clamped at the edges, divided by the number of pixels counted.</summary>
    public static float[] BoxMean(float[] v, int w, int h, int r)
    {
        // integral image (double so large pictures don't lose precision)
        var ii = new double[(w + 1) * (h + 1)];
        for (var y = 0; y < h; y++)
        {
            double row = 0;
            for (var x = 0; x < w; x++)
            {
                row += v[y * w + x];
                ii[(y + 1) * (w + 1) + x + 1] = ii[y * (w + 1) + x + 1] + row;
            }
        }
        var o = new float[w * h];
        for (var y = 0; y < h; y++)
        {
            int y0 = Math.Max(0, y - r), y1 = Math.Min(h, y + r + 1);
            for (var x = 0; x < w; x++)
            {
                int x0 = Math.Max(0, x - r), x1 = Math.Min(w, x + r + 1);
                var s = ii[y1 * (w + 1) + x1] - ii[y0 * (w + 1) + x1] - ii[y1 * (w + 1) + x0] + ii[y0 * (w + 1) + x0];
                o[y * w + x] = (float)(s / ((x1 - x0) * (y1 - y0)));
            }
        }
        return o;
    }
}

/// <summary>
/// A soft selection over a picture: one byte per pixel, 255 = fully selected (the subject), 0 = not selected.
/// Used for background removal / blur / colour and for the Magic Eraser's brush. Kept at a working resolution and
/// scaled to the picture when rendered.
/// </summary>
public sealed class SelectionMask
{
    public int Width { get; }
    public int Height { get; }
    public byte[] A { get; }

    public SelectionMask(int w, int h, byte[]? a = null)
    {
        Width = Math.Max(1, w); Height = Math.Max(1, h);
        A = a ?? new byte[Width * Height];
        if (A.Length != Width * Height) throw new ArgumentException("mask size");
    }

    public SelectionMask Clone() => new(Width, Height, (byte[])A.Clone());

    public byte this[int x, int y] => A[y * Width + x];

    /// <summary>The working size for a picture: the longest side at most <paramref name="maxSide"/>.</summary>
    public static (int W, int H) WorkingSize(int w, int h, int maxSide = 1024)
    {
        var s = Math.Min(1.0, maxSide / (double)Math.Max(w, h));
        return (Math.Max(1, (int)Math.Round(w * s)), Math.Max(1, (int)Math.Round(h * s)));
    }

    /// <summary>Reads a mask from a picture: gray masks use their brightness, others their alpha × brightness.</summary>
    public static SelectionMask FromBitmap(SKBitmap bmp)
    {
        var rgba = PixelBuf.Rgba(bmp);
        var m = new SelectionMask(bmp.Width, bmp.Height);
        for (var i = 0; i < m.A.Length; i++)
        {
            int r = rgba[i * 4], g = rgba[i * 4 + 1], b = rgba[i * 4 + 2], a = rgba[i * 4 + 3];
            var lum = (r * 299 + g * 587 + b * 114) / 1000;
            m.A[i] = (byte)(lum * a / 255);
        }
        return m;
    }

    public static SelectionMask FromPng(byte[] png)
    {
        using var bmp = SKBitmap.Decode(png) ?? throw new InvalidDataException("mask png");
        return FromBitmap(bmp);
    }

    /// <summary>The mask as an opaque gray picture (white = selected).</summary>
    public SKBitmap ToBitmap()
    {
        var bmp = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Gray8, SKAlphaType.Opaque));
        System.Runtime.InteropServices.Marshal.Copy(A, 0, bmp.GetPixels(), A.Length);
        return bmp;
    }

    /// <summary>The mask as an alpha-only bitmap, for compositing.</summary>
    public SKBitmap ToAlphaBitmap()
    {
        var bmp = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Alpha8, SKAlphaType.Premul));
        System.Runtime.InteropServices.Marshal.Copy(A, 0, bmp.GetPixels(), A.Length);
        return bmp;
    }

    public byte[] ToPng()
    {
        using var bmp = ToBitmap();
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>The mask resampled to another size (bilinear).</summary>
    public SelectionMask Resized(int w, int h)
    {
        if (w == Width && h == Height) return Clone();
        var o = new SelectionMask(w, h);
        for (var y = 0; y < h; y++)
        {
            var sy = Math.Clamp((y + 0.5) * Height / h - 0.5, 0, Height - 1);
            int y0 = (int)sy, y1 = Math.Min(Height - 1, y0 + 1); var fy = sy - y0;
            for (var x = 0; x < w; x++)
            {
                var sx = Math.Clamp((x + 0.5) * Width / w - 0.5, 0, Width - 1);
                int x0 = (int)sx, x1 = Math.Min(Width - 1, x0 + 1); var fx = sx - x0;
                var v = (A[y0 * Width + x0] * (1 - fx) + A[y0 * Width + x1] * fx) * (1 - fy)
                      + (A[y1 * Width + x0] * (1 - fx) + A[y1 * Width + x1] * fx) * fy;
                o.A[y * w + x] = (byte)Math.Clamp((int)Math.Round(v), 0, 255);
            }
        }
        return o;
    }

    /// <summary>Softens the edge: <paramref name="amount"/> is a fraction of the longest side (0.01 = 1%).</summary>
    public SelectionMask Feathered(float amount)
    {
        var r = (int)Math.Round(amount * Math.Max(Width, Height));
        if (r < 1) return Clone();
        var v = new float[A.Length];
        for (var i = 0; i < v.Length; i++) v[i] = A[i];
        // three box passes ≈ a gaussian
        var rr = Math.Max(1, r / 2);
        for (var k = 0; k < 3; k++) v = PixelBuf.BoxMean(v, Width, Height, rr);
        var o = new SelectionMask(Width, Height);
        for (var i = 0; i < v.Length; i++) o.A[i] = (byte)Math.Clamp((int)Math.Round(v[i]), 0, 255);
        return o;
    }

    public SelectionMask Inverted()
    {
        var o = new SelectionMask(Width, Height);
        for (var i = 0; i < A.Length; i++) o.A[i] = (byte)(255 - A[i]);
        return o;
    }

    public void Clear(byte value = 0) => Array.Fill(A, value);

    /// <summary>Share of the picture that is selected (0…1).</summary>
    public double Coverage()
    {
        long s = 0;
        foreach (var b in A) s += b;
        return s / (255.0 * A.Length);
    }

    /// <summary>The smallest rectangle (pixels) holding every pixel above <paramref name="threshold"/>, or null.</summary>
    public SKRectI? Bounds(byte threshold = 8)
    {
        int x0 = Width, y0 = Height, x1 = -1, y1 = -1;
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                if (A[y * Width + x] > threshold)
                {
                    if (x < x0) x0 = x; if (x > x1) x1 = x;
                    if (y < y0) y0 = y; if (y > y1) y1 = y;
                }
        return x1 < 0 ? null : new SKRectI(x0, y0, x1 + 1, y1 + 1);
    }

    /// <summary>Paints a stroke into the mask. Points are fractions of the picture; <paramref name="radius"/> is a
    /// fraction of the longest side; hardness 0…1 (1 = sharp edge); opacity 0…1; add = select, else deselect.</summary>
    public void Brush(IReadOnlyList<SKPoint> points, float radius, float hardness, bool add, float opacity = 1)
    {
        if (points.Count == 0) return;
        var rpx = Math.Max(0.5f, radius * Math.Max(Width, Height));
        var step = Math.Max(0.5f, rpx * 0.25f);
        var prev = new SKPoint(points[0].X * Width, points[0].Y * Height);
        Dab(prev, rpx, hardness, add, opacity);
        for (var i = 1; i < points.Count; i++)
        {
            var cur = new SKPoint(points[i].X * Width, points[i].Y * Height);
            var d = SKPoint.Distance(prev, cur);
            var n = (int)Math.Ceiling(d / step);
            for (var k = 1; k <= n; k++)
                Dab(new SKPoint(prev.X + (cur.X - prev.X) * k / n, prev.Y + (cur.Y - prev.Y) * k / n), rpx, hardness, add, opacity);
            prev = cur;
        }
    }

    void Dab(SKPoint c, float r, float hardness, bool add, float opacity)
    {
        int x0 = Math.Max(0, (int)Math.Floor(c.X - r)), x1 = Math.Min(Width - 1, (int)Math.Ceiling(c.X + r));
        int y0 = Math.Max(0, (int)Math.Floor(c.Y - r)), y1 = Math.Min(Height - 1, (int)Math.Ceiling(c.Y + r));
        var inner = r * Math.Clamp(hardness, 0, 1);
        for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                var d = MathF.Sqrt((x + 0.5f - c.X) * (x + 0.5f - c.X) + (y + 0.5f - c.Y) * (y + 0.5f - c.Y));
                if (d > r) continue;
                var f = d <= inner ? 1f : 1f - (d - inner) / Math.Max(0.001f, r - inner);
                f = f * f * (3 - 2 * f) * Math.Clamp(opacity, 0, 1); // smoothstep falloff
                var i = y * Width + x;
                if (add) A[i] = (byte)Math.Max(A[i], (int)Math.Round(255 * f));
                else A[i] = (byte)Math.Min(A[i], (int)Math.Round(255 * (1 - f)));
            }
    }

    // ------------------------------------------------------------------ automatic subject

    /// <summary>
    /// Finds the main subject without any AI model: the picture border is taken as background, colour models of
    /// background and subject are learned (k-means) and refined over a few rounds with smoothing, then the largest
    /// central region is kept, holes are filled and the edge is refined against the picture. Works best when the
    /// subject stands out from its surroundings; the selection brush fixes the rest.
    /// </summary>
    public static SelectionMask AutoSubject(SKBitmap picture, int workSide = 320, int outSide = 1024)
    {
        var (w, h) = WorkingSize(picture.Width, picture.Height, workSide);
        using var small = PixelBuf.Scale(picture, w, h);
        var rgba = PixelBuf.Rgba(small);
        var n = w * h;
        var col = new float[n * 3];
        for (var i = 0; i < n; i++)
        {
            // slightly perceptual: work on gamma-encoded RGB scaled to 0…1
            col[i * 3] = rgba[i * 4] / 255f; col[i * 3 + 1] = rgba[i * 4 + 1] / 255f; col[i * 3 + 2] = rgba[i * 4 + 2] / 255f;
        }

        // 1. border band = sure background; transparent pixels are background too
        var band = Math.Max(2, Math.Min(w, h) / 25);
        var sureBg = new bool[n];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (x < band || y < band || x >= w - band || y >= h - band || rgba[(y * w + x) * 4 + 3] < 20) sureBg[y * w + x] = true;

        // 2. initial guess: how unlike the border colours each pixel is, with a mild centre prior
        var bgModel = ColorModel.Fit(col, Enumerable.Range(0, n).Where(i => sureBg[i]).ToArray(), 6, 1);
        var p = new float[n];
        var dist = new float[n];
        float maxD = 1e-6f;
        for (var i = 0; i < n; i++) { dist[i] = bgModel.MinDistMix(col, i); if (dist[i] > maxD) maxD = dist[i]; }
        // robust scale: 95th percentile of the distances
        var sorted = (float[])dist.Clone(); Array.Sort(sorted);
        var scale = Math.Max(0.18f, sorted[(int)(n * 0.98)]); // never call small shade changes "subject"
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                if (sureBg[i]) { p[i] = 0; continue; }
                float dx = (x + 0.5f) / w - 0.5f, dy = (y + 0.5f) / h - 0.5f;
                var centre = 1f - Math.Min(1f, (dx * dx + dy * dy) * 2.2f);
                p[i] = Math.Clamp(dist[i] / scale, 0, 1) * (0.65f + 0.35f * centre);
            }
        var fg = Threshold(PixelBuf.BoxMean(p, w, h, 1), 0.35f, sureBg);
        if (fg.Count(b => b) < n / 200) fg = Threshold(p, 0.2f, sureBg); // faint subject: be more generous

        // 3. a few GrabCut-like rounds: fit colour models to the current split, relabel, smooth
        for (var round = 0; round < 4; round++)
        {
            var fgIdx = new List<int>(); var bgIdx = new List<int>();
            for (var i = 0; i < n; i++) (fg[i] ? fgIdx : bgIdx).Add(i);
            if (fgIdx.Count < 10 || bgIdx.Count < 10) break;
            var fgM = ColorModel.Fit(col, Sample(fgIdx, 6000), 5, round + 7);
            var bgM = ColorModel.Fit(col, Sample(bgIdx, 6000), 6, round + 13);
            var score = new float[n];
            for (var i = 0; i < n; i++)
            {
                if (sureBg[i]) { score[i] = 0; continue; }
                var df = fgM.MinDist(col, i); var db = bgM.MinDistMix(col, i);
                score[i] = db / (df + db + 1e-6f); // 1 = like the subject, 0 = like the background
                // keep some memory of the previous label so thin details don't flip back and forth
                score[i] = score[i] * 0.8f + (fg[i] ? 0.2f : 0f);
            }
            fg = Threshold(PixelBuf.BoxMean(score, w, h, 1), 0.5f, sureBg);
        }

        // 4. clean up: keep the main region, fill holes
        fg = MainComponent(fg, w, h);
        fg = FillHoles(fg, w, h);
        var m = new SelectionMask(w, h);
        for (var i = 0; i < n; i++) m.A[i] = fg[i] ? (byte)255 : (byte)0;

        // 5. refine the edge against the picture at the output size
        var (ow, oh) = WorkingSize(picture.Width, picture.Height, outSide);
        var up = m.Resized(ow, oh);
        using var guide = PixelBuf.Scale(picture, ow, oh);
        return up.Refined(guide, Math.Max(2, Math.Max(ow, oh) / 160));
    }

    static int[] Sample(List<int> idx, int max)
    {
        if (idx.Count <= max) return idx.ToArray();
        var o = new int[max];
        var stepD = idx.Count / (double)max;
        for (var k = 0; k < max; k++) o[k] = idx[(int)(k * stepD)];
        return o;
    }

    static bool[] Threshold(float[] v, float t, bool[] sureBg)
    {
        var o = new bool[v.Length];
        for (var i = 0; i < v.Length; i++) o[i] = !sureBg[i] && v[i] >= t;
        return o;
    }

    /// <summary>Keeps the connected regions that matter: the biggest one, plus any other region at least a third of
    /// its size (so a subject split by a thin gap stays whole).</summary>
    static bool[] MainComponent(bool[] fg, int w, int h)
    {
        var label = new int[fg.Length];
        var sizes = new List<int> { 0 };
        var stack = new Stack<int>();
        for (var s = 0; s < fg.Length; s++)
        {
            if (!fg[s] || label[s] != 0) continue;
            var id = sizes.Count; var count = 0;
            label[s] = id; stack.Push(s);
            while (stack.Count > 0)
            {
                var i = stack.Pop(); count++;
                int x = i % w, y = i / w;
                if (x > 0 && fg[i - 1] && label[i - 1] == 0) { label[i - 1] = id; stack.Push(i - 1); }
                if (x < w - 1 && fg[i + 1] && label[i + 1] == 0) { label[i + 1] = id; stack.Push(i + 1); }
                if (y > 0 && fg[i - w] && label[i - w] == 0) { label[i - w] = id; stack.Push(i - w); }
                if (y < h - 1 && fg[i + w] && label[i + w] == 0) { label[i + w] = id; stack.Push(i + w); }
            }
            sizes.Add(count);
        }
        if (sizes.Count == 1) return fg;
        var biggest = sizes.Max();
        var o = new bool[fg.Length];
        for (var i = 0; i < fg.Length; i++) o[i] = label[i] != 0 && sizes[label[i]] * 3 >= biggest;
        return o;
    }

    /// <summary>Background pixels not reachable from the picture border become subject (holes inside the subject).</summary>
    static bool[] FillHoles(bool[] fg, int w, int h)
    {
        var outside = new bool[fg.Length];
        var stack = new Stack<int>();
        void Seed(int i) { if (!fg[i] && !outside[i]) { outside[i] = true; stack.Push(i); } }
        for (var x = 0; x < w; x++) { Seed(x); Seed((h - 1) * w + x); }
        for (var y = 0; y < h; y++) { Seed(y * w); Seed(y * w + w - 1); }
        while (stack.Count > 0)
        {
            var i = stack.Pop(); int x = i % w, y = i / w;
            if (x > 0) Seed(i - 1);
            if (x < w - 1) Seed(i + 1);
            if (y > 0) Seed(i - w);
            if (y < h - 1) Seed(i + w);
        }
        var o = new bool[fg.Length];
        for (var i = 0; i < fg.Length; i++) o[i] = fg[i] || !outside[i];
        return o;
    }

    /// <summary>Edge refinement with a guided filter (He et al.): the mask's edge snaps to edges in the picture and
    /// becomes soft where the picture is soft (hair, blur). <paramref name="guide"/> must be the mask's size.</summary>
    public SelectionMask Refined(SKBitmap guide, int radius, float eps = 0.004f)
    {
        if (guide.Width != Width || guide.Height != Height) throw new ArgumentException("guide size");
        var rgba = PixelBuf.Rgba(guide);
        int w = Width, h = Height, n = w * h;
        var I = new float[n]; var p = new float[n];
        for (var i = 0; i < n; i++)
        {
            I[i] = (rgba[i * 4] * 0.299f + rgba[i * 4 + 1] * 0.587f + rgba[i * 4 + 2] * 0.114f) / 255f;
            p[i] = A[i] / 255f;
        }
        var II = new float[n]; var Ip = new float[n];
        for (var i = 0; i < n; i++) { II[i] = I[i] * I[i]; Ip[i] = I[i] * p[i]; }
        var mI = PixelBuf.BoxMean(I, w, h, radius);
        var mp = PixelBuf.BoxMean(p, w, h, radius);
        var mII = PixelBuf.BoxMean(II, w, h, radius);
        var mIp = PixelBuf.BoxMean(Ip, w, h, radius);
        var a = new float[n]; var b = new float[n];
        for (var i = 0; i < n; i++)
        {
            var varI = mII[i] - mI[i] * mI[i];
            var cov = mIp[i] - mI[i] * mp[i];
            a[i] = cov / (varI + eps);
            b[i] = mp[i] - a[i] * mI[i];
        }
        var ma = PixelBuf.BoxMean(a, w, h, radius);
        var mb = PixelBuf.BoxMean(b, w, h, radius);
        var o = new SelectionMask(w, h);
        for (var i = 0; i < n; i++)
        {
            var q = ma[i] * I[i] + mb[i];
            // keep sure areas sure: only the band around the edge changes
            if (mp[i] >= 0.999f) q = 1; else if (mp[i] <= 0.001f) q = 0;
            o.A[i] = (byte)Math.Clamp((int)Math.Round(q * 255), 0, 255);
        }
        return o;
    }

    /// <summary>Refines just the edge (the picture is scaled to the mask's size first).</summary>
    public SelectionMask RefinedWith(SKBitmap picture)
    {
        using var g = PixelBuf.Scale(picture, Width, Height);
        return Refined(g, Math.Max(2, Math.Max(Width, Height) / 160));
    }

    /// <summary>A small k-means colour model: k cluster centres in RGB.</summary>
    sealed class ColorModel
    {
        readonly float[] _c;
        readonly int _k;
        ColorModel(float[] c, int k) { _c = c; _k = k; }

        public float MinDist(float[] col, int i)
        {
            float r = col[i * 3], g = col[i * 3 + 1], b = col[i * 3 + 2];
            var best = float.MaxValue;
            for (var k = 0; k < _k; k++)
            {
                float dr = r - _c[k * 3], dg = g - _c[k * 3 + 1], db = b - _c[k * 3 + 2];
                var d = dr * dr * 0.9f + dg * dg * 1.2f + db * db * 0.7f;
                if (d < best) best = d;
            }
            return MathF.Sqrt(best);
        }

        /// <summary>Like <see cref="MinDist"/>, but a blend of two model colours also counts as close (edges where two
        /// background areas meet, such as a horizon, are mixes of both and aren't the subject).</summary>
        public float MinDistMix(float[] col, int i)
        {
            float r = col[i * 3], g = col[i * 3 + 1], b = col[i * 3 + 2];
            var best = MinDist(col, i); best *= best;
            for (var p = 0; p < _k; p++)
                for (var q = p + 1; q < _k; q++)
                {
                    float ar = _c[p * 3], ag = _c[p * 3 + 1], ab = _c[p * 3 + 2];
                    float vr = _c[q * 3] - ar, vg = _c[q * 3 + 1] - ag, vb = _c[q * 3 + 2] - ab;
                    var len = vr * vr + vg * vg + vb * vb;
                    if (len < 1e-6f) continue;
                    var t = Math.Clamp(((r - ar) * vr + (g - ag) * vg + (b - ab) * vb) / len, 0, 1);
                    float dr = r - (ar + vr * t), dg = g - (ag + vg * t), db = b - (ab + vb * t);
                    var d = dr * dr * 0.9f + dg * dg * 1.2f + db * db * 0.7f;
                    if (d < best) best = d;
                }
            return MathF.Sqrt(best);
        }

        public static ColorModel Fit(float[] col, int[] idx, int k, int seed)
        {
            if (idx.Length == 0) return new ColorModel(new float[] { 0.5f, 0.5f, 0.5f }, 1);
            k = Math.Min(k, idx.Length);
            var rnd = new Random(seed);
            var c = new float[k * 3];
            // k-means++ seeding
            var first = idx[rnd.Next(idx.Length)];
            Array.Copy(col, first * 3, c, 0, 3);
            var d2 = new float[idx.Length];
            for (var j = 1; j < k; j++)
            {
                double sum = 0;
                for (var t = 0; t < idx.Length; t++)
                {
                    var best = float.MaxValue;
                    for (var q = 0; q < j; q++)
                    {
                        float dr = col[idx[t] * 3] - c[q * 3], dg = col[idx[t] * 3 + 1] - c[q * 3 + 1], db = col[idx[t] * 3 + 2] - c[q * 3 + 2];
                        best = Math.Min(best, dr * dr + dg * dg + db * db);
                    }
                    d2[t] = best; sum += best;
                }
                var pick = rnd.NextDouble() * sum; var chosen = idx[^1];
                for (var t = 0; t < idx.Length; t++) { pick -= d2[t]; if (pick <= 0) { chosen = idx[t]; break; } }
                Array.Copy(col, chosen * 3, c, j * 3, 3);
            }
            var sums = new double[k * 3]; var counts = new int[k];
            for (var it = 0; it < 8; it++)
            {
                Array.Clear(sums); Array.Clear(counts);
                foreach (var i in idx)
                {
                    int bestK = 0; var best = float.MaxValue;
                    for (var q = 0; q < k; q++)
                    {
                        float dr = col[i * 3] - c[q * 3], dg = col[i * 3 + 1] - c[q * 3 + 1], db = col[i * 3 + 2] - c[q * 3 + 2];
                        var d = dr * dr + dg * dg + db * db;
                        if (d < best) { best = d; bestK = q; }
                    }
                    counts[bestK]++;
                    for (var ch = 0; ch < 3; ch++) sums[bestK * 3 + ch] += col[i * 3 + ch];
                }
                for (var q = 0; q < k; q++)
                    if (counts[q] > 0)
                        for (var ch = 0; ch < 3; ch++) c[q * 3 + ch] = (float)(sums[q * 3 + ch] / counts[q]);
            }
            return new ColorModel(c, k);
        }
    }
}
