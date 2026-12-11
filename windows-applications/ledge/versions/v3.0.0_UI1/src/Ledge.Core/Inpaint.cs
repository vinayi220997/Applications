using SkiaSharp;

namespace Ledge.Core;

/// <summary>The rebuilt part of a picture: an RGBA patch (transparent outside the erased area, softly blended at its
/// edge) and where it goes in the picture, in pixels.</summary>
public sealed record InpaintResult(SKBitmap Patch, SKRectI Rect) : IDisposable
{
    public void Dispose() => Patch.Dispose();

    public byte[] PatchPng()
    {
        using var img = SKImage.FromBitmap(Patch);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}

/// <summary>
/// Content-aware fill for the Magic Eraser, fully offline. It rebuilds the brushed area from the rest of the picture
/// with multi-scale PatchMatch (Barnes et al. 2009) and patch voting (Wexler et al. 2007): every 7×7 patch touching the
/// hole is matched to the most similar patch elsewhere in the picture, the hole is re-coloured from those matches, and
/// this repeats from a coarse version of the picture up to full detail, so textures and straight structures continue
/// across the hole instead of being smeared or painted one colour.
/// </summary>
public static class Inpaint
{
    const int R = 3;            // patch radius → 7×7 patches
    const byte HoleAt = 20;     // mask values above this are erased

    /// <summary>Rebuilds the area selected in <paramref name="mask"/> (any size; it's scaled to the picture).
    /// Returns null when nothing is selected. Different <paramref name="seed"/>s give different results ("Retry").</summary>
    public static InpaintResult? Fill(SKBitmap picture, SelectionMask mask, int seed = 1, IProgress<double>? progress = null,
        CancellationToken ct = default, int maxWorkSide = 1000, OnnxEngine.InpaintModel? model = null)
    {
        int W = picture.Width, H = picture.Height;
        var full = mask.Width == W && mask.Height == H ? mask : mask.Resized(W, H);
        var holeBox = full.Bounds(HoleAt);
        if (holeBox is not { } hb) return null;

        // context region: the hole plus generous surroundings to copy from
        var margin = Math.Max(48, (int)(Math.Max(hb.Width, hb.Height) * 0.9));
        var region = new SKRectI(Math.Max(0, hb.Left - margin), Math.Max(0, hb.Top - margin),
                                 Math.Min(W, hb.Right + margin), Math.Min(H, hb.Bottom + margin));
        int rw = region.Width, rh = region.Height;

        // the region's pixels and hole (slightly grown so the edge of an object doesn't leave a ghost outline)
        using var regionBmp = new SKBitmap(new SKImageInfo(rw, rh, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(regionBmp)) { c.Clear(SKColors.Transparent); c.DrawBitmap(picture, -region.Left, -region.Top); }
        var regionRgba = PixelBuf.Rgba(regionBmp);
        var holeFull = new bool[rw * rh];
        for (var y = 0; y < rh; y++)
            for (var x = 0; x < rw; x++)
                holeFull[y * rw + x] = full.A[(y + region.Top) * W + x + region.Left] > HoleAt;
        holeFull = Dilate(holeFull, rw, rh, Math.Max(2, Math.Max(rw, rh) / 300 + 1));

        // work at most maxWorkSide pixels across so large pictures don't freeze; the result is scaled back up
        var s = Math.Min(1.0, maxWorkSide / (double)Math.Max(rw, rh));
        int ww = Math.Max(8, (int)Math.Round(rw * s)), wh = Math.Max(8, (int)Math.Round(rh * s));
        double sx = s, sy = s;
        if (model != null) { (ww, wh) = model.WorkSize(rw, rh); sx = ww / (double)rw; sy = wh / (double)rh; }
        float[] img; bool[] hole;
        if (ww == rw && wh == rh) { img = ToFloat(regionRgba, rw * rh); hole = holeFull; }
        else
        {
            using var small = PixelBuf.Scale(regionBmp, ww, wh);
            img = ToFloat(PixelBuf.Rgba(small), ww * wh);
            hole = new bool[ww * wh];
            for (var y = 0; y < wh; y++)
                for (var x = 0; x < ww; x++)
                {
                    // a work pixel is a hole when any full-size pixel under it is
                    int x0 = (int)(x / sx), x1 = Math.Min(rw, (int)Math.Ceiling((x + 1) / sx));
                    int y0 = (int)(y / sy), y1 = Math.Min(rh, (int)Math.Ceiling((y + 1) / sy));
                    var any = false;
                    for (var yy = y0; yy < y1 && !any; yy++)
                        for (var xx = x0; xx < x1; xx++) if (holeFull[yy * rw + xx]) { any = true; break; }
                    hole[y * ww + x] = any;
                }
        }

        progress?.Report(0.05);
        var result = model != null ? model.Run(img, hole, ww, wh, ct) : Solve(img, hole, ww, wh, new Random(seed), progress, ct);

        // back to the region's full size: rebuilt colours inside the hole, original outside
        byte[] outRgba = (byte[])regionRgba.Clone();
        byte[] resBytes = FromFloat(result, ww * wh);
        byte[] up;
        if (ww == rw && wh == rh) up = resBytes;
        else
        {
            using var rb = PixelBuf.FromRgba(resBytes, ww, wh);
            using var big = PixelBuf.Scale(rb, rw, rh);
            up = PixelBuf.Rgba(big);
        }
        // soft edge: alpha is the hole feathered by a couple of pixels, never below the hole itself
        var soft = new float[rw * rh];
        for (var i = 0; i < soft.Length; i++) soft[i] = holeFull[i] ? 1 : 0;
        var fr = Math.Max(1, Math.Max(rw, rh) / 500 + 1);
        var blurred = PixelBuf.BoxMean(PixelBuf.BoxMean(soft, rw, rh, fr), rw, rh, fr);
        for (var i = 0; i < soft.Length; i++)
        {
            var a = holeFull[i] ? 1f : Math.Clamp(blurred[i] * 2f, 0, 1);
            outRgba[i * 4] = up[i * 4]; outRgba[i * 4 + 1] = up[i * 4 + 1]; outRgba[i * 4 + 2] = up[i * 4 + 2];
            outRgba[i * 4 + 3] = (byte)Math.Round(a * regionRgba[i * 4 + 3]);
        }
        progress?.Report(1);
        return new InpaintResult(PixelBuf.FromRgba(outRgba, rw, rh), region);
    }

    // ------------------------------------------------------------------ solver

    sealed class Level
    {
        public int W, H;
        public float[] Img = null!;   // RGB, 3 floats per pixel, 0…255
        public bool[] Hole = null!;
        public bool[] Valid = null!;  // pixel is the centre of a patch with no hole pixel in it
        public int[] ValidList = null!;
        public float[] Conf = null!;  // how much a pixel's colour can be trusted: 1 outside the hole, fading inside
    }

    static float[] Solve(float[] img, bool[] hole, int w, int h, Random rnd, IProgress<double>? progress, CancellationToken ct)
    {
        // pyramid: halve until the hole is only a few patches across (or the picture gets tiny)
        var levels = new List<Level> { MakeLevel(img, hole, w, h) };
        while (true)
        {
            var top = levels[^1];
            var hb = HoleBounds(top.Hole, top.W, top.H);
            if (hb.W <= 2 * (2 * R + 1) || Math.Min(top.W, top.H) / 2 < 4 * (2 * R + 1)) break;
            var (ni, nh, nw, nhh) = Down(top.Img, top.Hole, top.W, top.H);
            var lv = MakeLevel(ni, nh, nw, nhh);
            if (lv.ValidList.Length < 16) break;
            levels.Add(lv);
        }
        if (levels[0].ValidList.Length == 0)
        {
            // nothing to copy from (the whole region is erased): smooth fill only
            var only = (float[])img.Clone(); Diffuse(only, hole, w, h); return only;
        }

        var coarsest = levels[^1];
        Diffuse(coarsest.Img, coarsest.Hole, coarsest.W, coarsest.H); // first guess: colours flowing in from the edge
        int[]? nnf = null; // per target pixel: index of source centre
        double totalWork = levels.Sum(l => (double)l.W * l.H), done = 0;
        for (var li = levels.Count - 1; li >= 0; li--)
        {
            ct.ThrowIfCancellationRequested();
            var L = levels[li];
            if (L.ValidList.Length == 0) continue;
            var targets = Dilate(L.Hole, L.W, L.H, R);
            if (nnf == null) nnf = RandomNnf(L, targets, rnd);
            else
            {
                nnf = UpsampleNnf(nnf, levels[li + 1], L, targets, rnd);
                Vote(L, nnf, targets, null); // carry the coarse answer up before refining
            }
            var dist = new float[L.W * L.H];
            for (var i = 0; i < dist.Length; i++) if (targets[i]) dist[i] = Dist(L, i % L.W, i / L.W, nnf[i], float.MaxValue);
            var emIters = li == levels.Count - 1 ? 10 : li == 0 ? 6 : 6;
            for (var em = 0; em < emIters; em++)
            {
                ct.ThrowIfCancellationRequested();
                for (var pm = 0; pm < (em == 0 ? 4 : 3); pm++)
                {
                    PatchMatch(L, nnf, dist, targets, pm % 2 == 1, rnd, ct);
                }
                Vote(L, nnf, targets, dist);
                // distances changed with the new colours
                Parallel.For(0, L.H, y => { for (int x = 0, i = y * L.W; x < L.W; x++, i++) if (targets[i]) dist[i] = Dist(L, x, y, nnf[i], float.MaxValue); });
                progress?.Report(Math.Min(0.98, (done + (double)L.W * L.H * (em + 1) / emIters) / totalWork));
            }
            done += (double)L.W * L.H;
        }
        return levels[0].Img;
    }

    static Level MakeLevel(float[] img, bool[] hole, int w, int h)
    {
        var L = new Level { W = w, H = h, Img = img, Hole = hole };
        // a centre is valid when its whole patch is inside the picture and holds no hole pixel
        var ii = new int[(w + 1) * (h + 1)];
        for (var y = 0; y < h; y++)
        {
            var row = 0;
            for (var x = 0; x < w; x++) { row += hole[y * w + x] ? 1 : 0; ii[(y + 1) * (w + 1) + x + 1] = ii[y * (w + 1) + x + 1] + row; }
        }
        L.Valid = new bool[w * h];
        var list = new List<int>();
        for (var y = R; y < h - R; y++)
            for (var x = R; x < w - R; x++)
            {
                int x0 = x - R, x1 = x + R + 1, y0 = y - R, y1 = y + R + 1;
                var cnt = ii[y1 * (w + 1) + x1] - ii[y0 * (w + 1) + x1] - ii[y1 * (w + 1) + x0] + ii[y0 * (w + 1) + x0];
                if (cnt == 0) { L.Valid[y * w + x] = true; list.Add(y * w + x); }
            }
        L.ValidList = list.ToArray();
        // confidence: 1.3^-(distance into the hole) (Wexler et al.), so structure flows in from the edge
        var dist = new int[w * h];
        var q = new Queue<int>();
        for (var i = 0; i < dist.Length; i++) { if (hole[i]) dist[i] = int.MaxValue; else { dist[i] = 0; q.Enqueue(i); } }
        while (q.Count > 0)
        {
            var i = q.Dequeue(); int x = i % w, y = i / w, d = dist[i] + 1;
            if (x > 0 && dist[i - 1] > d) { dist[i - 1] = d; q.Enqueue(i - 1); }
            if (x < w - 1 && dist[i + 1] > d) { dist[i + 1] = d; q.Enqueue(i + 1); }
            if (y > 0 && dist[i - w] > d) { dist[i - w] = d; q.Enqueue(i - w); }
            if (y < h - 1 && dist[i + w] > d) { dist[i + w] = d; q.Enqueue(i + w); }
        }
        L.Conf = new float[w * h];
        for (var i = 0; i < dist.Length; i++) L.Conf[i] = dist[i] == int.MaxValue ? 0.001f : MathF.Max(0.001f, MathF.Pow(1.3f, -dist[i]));
        return L;
    }

    static (int X, int Y, int W, int H) HoleBounds(bool[] hole, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (var i = 0; i < hole.Length; i++)
            if (hole[i]) { int x = i % w, y = i / w; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        return x1 < 0 ? (0, 0, 0, 0) : (x0, y0, Math.Max(x1 - x0 + 1, y1 - y0 + 1), y1 - y0 + 1);
    }

    static (float[] img, bool[] hole, int w, int h) Down(float[] img, bool[] hole, int w, int h)
    {
        int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
        var o = new float[nw * nh * 3]; var oh = new bool[nw * nh];
        for (var y = 0; y < nh; y++)
            for (var x = 0; x < nw; x++)
            {
                float r = 0, g = 0, b = 0; var n = 0; var anyHole = false;
                for (var dy = 0; dy < 2; dy++)
                    for (var dx = 0; dx < 2; dx++)
                    {
                        int sx = Math.Min(w - 1, x * 2 + dx), sy = Math.Min(h - 1, y * 2 + dy), si = sy * w + sx;
                        if (hole[si]) { anyHole = true; continue; }
                        r += img[si * 3]; g += img[si * 3 + 1]; b += img[si * 3 + 2]; n++;
                    }
                var i = y * nw + x;
                oh[i] = anyHole;
                if (n > 0) { o[i * 3] = r / n; o[i * 3 + 1] = g / n; o[i * 3 + 2] = b / n; }
            }
        return (o, oh, nw, nh);
    }

    /// <summary>Fills the hole by repeatedly averaging known neighbours inward ("onion peel").</summary>
    static void Diffuse(float[] img, bool[] hole, int w, int h)
    {
        var known = new bool[hole.Length];
        for (var i = 0; i < hole.Length; i++) known[i] = !hole[i];
        var remaining = hole.Count(b => b);
        var guard = 0;
        while (remaining > 0 && guard++ < w + h)
        {
            var newly = new List<int>();
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var i = y * w + x;
                    if (known[i]) continue;
                    float r = 0, g = 0, b = 0; var n = 0;
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                            var j = ny * w + nx;
                            if (!known[j]) continue;
                            r += img[j * 3]; g += img[j * 3 + 1]; b += img[j * 3 + 2]; n++;
                        }
                    if (n == 0) continue;
                    img[i * 3] = r / n; img[i * 3 + 1] = g / n; img[i * 3 + 2] = b / n;
                    newly.Add(i);
                }
            if (newly.Count == 0) break;
            foreach (var i in newly) known[i] = true;
            remaining -= newly.Count;
        }
    }

    static int[] RandomNnf(Level L, bool[] targets, Random rnd)
    {
        var nnf = new int[L.W * L.H];
        for (var i = 0; i < nnf.Length; i++)
            nnf[i] = targets[i] ? (L.Valid[i] ? i : L.ValidList[rnd.Next(L.ValidList.Length)]) : i;
        return nnf;
    }

    static int[] UpsampleNnf(int[] coarse, Level C, Level F, bool[] targets, Random rnd)
    {
        var nnf = new int[F.W * F.H];
        for (var y = 0; y < F.H; y++)
            for (var x = 0; x < F.W; x++)
            {
                var i = y * F.W + x;
                if (!targets[i]) { nnf[i] = i; continue; }
                int cx = Math.Min(C.W - 1, x / 2), cy = Math.Min(C.H - 1, y / 2);
                var cs = coarse[cy * C.W + cx];
                int sx = cs % C.W * 2 + x % 2, sy = cs / C.W * 2 + y % 2;
                sx = Math.Clamp(sx, R, F.W - R - 1); sy = Math.Clamp(sy, R, F.H - R - 1);
                var si = sy * F.W + sx;
                nnf[i] = si >= 0 && si < nnf.Length && F.Valid[si] ? si : F.ValidList[rnd.Next(F.ValidList.Length)];
            }
        return nnf;
    }

    /// <summary>Sum of squared colour differences between the patch at target (tx,ty) and the patch centred on source
    /// index <paramref name="s"/>; stops early once it passes <paramref name="cutoff"/>.</summary>
    static float Dist(Level L, int tx, int ty, int s, float cutoff)
    {
        int w = L.W, h = L.H, sx = s % w, sy = s / w;
        var img = L.Img;
        float sum = 0;
        for (var dy = -R; dy <= R; dy++)
        {
            var ty2 = ty + dy;
            if (ty2 < 0 || ty2 >= h) continue;
            var trow = ty2 * w; var srow = (sy + dy) * w;
            for (var dx = -R; dx <= R; dx++)
            {
                var tx2 = tx + dx;
                if (tx2 < 0 || tx2 >= w) continue;
                int ti = (trow + tx2) * 3, si = (srow + sx + dx) * 3;
                float a = img[ti] - img[si], b = img[ti + 1] - img[si + 1], c = img[ti + 2] - img[si + 2];
                sum += a * a + b * b + c * c;
            }
            if (sum > cutoff) return sum;
        }
        return sum;
    }

    /// <summary>One PatchMatch sweep. The rows holding targets are split into bands swept in parallel (each band
    /// propagates within itself), so big erasures use every core.</summary>
    static void PatchMatch(Level L, int[] nnf, float[] dist, bool[] targets, bool reverse, Random rnd, CancellationToken ct)
    {
        int w = L.W, h = L.H, top = h, bottom = -1;
        for (var i = 0; i < targets.Length; i++) if (targets[i]) { var y = i / w; if (y < top) top = y; if (y > bottom) bottom = y; }
        if (bottom < 0) return;
        var rows = bottom - top + 1;
        var bands = Math.Clamp(Math.Min(Environment.ProcessorCount, rows / 24), 1, 32);
        var seeds = Enumerable.Range(0, bands).Select(_ => rnd.Next()).ToArray();
        // alternate the band borders between sweeps so seams don't stay in one place
        var shift = reverse ? rows / bands / 2 : 0;
        Parallel.For(0, bands, new ParallelOptions { CancellationToken = ct }, b =>
        {
            var y0 = top + Math.Min(rows, b * rows / bands + (b == 0 ? 0 : shift));
            var y1 = top + Math.Min(rows, (b + 1) * rows / bands + (b == bands - 1 ? 0 : shift));
            if (y1 > y0) Sweep(L, nnf, dist, targets, reverse, new Random(seeds[b]), ct, y0, y1);
        });
    }

    static void Sweep(Level L, int[] nnf, float[] dist, bool[] targets, bool reverse, Random rnd, CancellationToken ct, int rowFrom, int rowTo)
    {
        int w = L.W, h = L.H;
        var step = reverse ? -1 : 1;
        int yStart = reverse ? rowTo - 1 : rowFrom, yEnd = reverse ? rowFrom - 1 : rowTo;
        int xStart = reverse ? w - 1 : 0, xEnd = reverse ? -1 : w;
        var maxR = Math.Max(w, h);
        for (var y = yStart; y != yEnd; y += step)
        {
            if ((y & 31) == 0) ct.ThrowIfCancellationRequested();
            for (var x = xStart; x != xEnd; x += step)
            {
                var i = y * w + x;
                if (!targets[i]) continue;
                var best = nnf[i]; var bestD = dist[i];
                // propagation: the neighbour's match, shifted by one
                int px = x - step;
                if (px >= 0 && px < w && targets[y * w + px])
                {
                    var cand = nnf[y * w + px] + step;
                    if (cand >= 0 && cand < nnf.Length && L.Valid[cand] && cand != best)
                    {
                        var d = Dist(L, x, y, cand, bestD);
                        if (d < bestD) { bestD = d; best = cand; }
                    }
                }
                int py = y - step;
                if (py >= 0 && py < h && targets[py * w + x])
                {
                    var cand = nnf[py * w + x] + step * w;
                    if (cand >= 0 && cand < nnf.Length && L.Valid[cand] && cand != best)
                    {
                        var d = Dist(L, x, y, cand, bestD);
                        if (d < bestD) { bestD = d; best = cand; }
                    }
                }
                // random search around the current best, shrinking the window
                int bx = best % w, by = best / w;
                for (var rad = maxR; rad >= 1; rad /= 2)
                {
                    int cx = bx + rnd.Next(-rad, rad + 1), cy = by + rnd.Next(-rad, rad + 1);
                    if (cx < R || cy < R || cx >= w - R || cy >= h - R) continue;
                    var cand = cy * w + cx;
                    if (!L.Valid[cand] || cand == best) continue;
                    var d = Dist(L, x, y, cand, bestD);
                    if (d < bestD) { bestD = d; best = cand; bx = cx; by = cy; }
                }
                // an occasional jump anywhere keeps it from getting stuck in one part of the picture
                if (rnd.Next(8) == 0)
                {
                    var cand = L.ValidList[rnd.Next(L.ValidList.Length)];
                    var d = Dist(L, x, y, cand, bestD);
                    if (d < bestD) { bestD = d; best = cand; }
                }
                nnf[i] = best; dist[i] = bestD;
            }
        }
    }

    /// <summary>Re-colours every hole pixel as the weighted average of what the overlapping matched patches say it
    /// should be. Better matches weigh more, which keeps the result sharp.</summary>
    static void Vote(Level L, int[] nnf, bool[] targets, float[]? dist)
    {
        int w = L.W, h = L.H;
        var acc = new double[w * h * 3]; var wsum = new double[w * h];
        // weight scale from the typical match quality
        double sigma2 = 1;
        if (dist != null)
        {
            var ds = new List<float>();
            for (var i = 0; i < dist.Length; i += 3) if (targets[i]) ds.Add(dist[i]);
            if (ds.Count > 0) { ds.Sort(); sigma2 = Math.Max(1, ds[(int)(ds.Count * 0.75)]); }
        }
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var t = y * w + x;
                if (!targets[t]) continue;
                int s = nnf[t], sx = s % w, sy = s / w;
                var wt = (dist == null ? 1.0 : Math.Exp(-dist[t] / (2 * sigma2))) * L.Conf[t];
                if (wt < 1e-12) wt = 1e-12;
                for (var dy = -R; dy <= R; dy++)
                {
                    var ty = y + dy;
                    if (ty < 0 || ty >= h) continue;
                    for (var dx = -R; dx <= R; dx++)
                    {
                        var tx = x + dx;
                        if (tx < 0 || tx >= w) continue;
                        var ti = ty * w + tx;
                        if (!L.Hole[ti]) continue;
                        var si = ((sy + dy) * w + sx + dx) * 3;
                        acc[ti * 3] += L.Img[si] * wt; acc[ti * 3 + 1] += L.Img[si + 1] * wt; acc[ti * 3 + 2] += L.Img[si + 2] * wt;
                        wsum[ti] += wt;
                    }
                }
            }
        for (var i = 0; i < w * h; i++)
            if (L.Hole[i] && wsum[i] > 0)
            {
                L.Img[i * 3] = (float)(acc[i * 3] / wsum[i]);
                L.Img[i * 3 + 1] = (float)(acc[i * 3 + 1] / wsum[i]);
                L.Img[i * 3 + 2] = (float)(acc[i * 3 + 2] / wsum[i]);
            }
    }

    // ------------------------------------------------------------------ helpers

    static bool[] Dilate(bool[] m, int w, int h, int r)
    {
        if (r <= 0) return (bool[])m.Clone();
        // separable square dilation
        var tmp = new bool[m.Length]; var o = new bool[m.Length];
        for (var y = 0; y < h; y++)
        {
            var last = -1_000_000;
            for (var x = 0; x < w; x++) { if (m[y * w + x]) last = x; if (x - last <= r) tmp[y * w + x] = true; }
            last = 1_000_000;
            for (var x = w - 1; x >= 0; x--) { if (m[y * w + x]) last = x; if (last - x <= r) tmp[y * w + x] = true; }
        }
        for (var x = 0; x < w; x++)
        {
            var last = -1_000_000;
            for (var y = 0; y < h; y++) { if (tmp[y * w + x]) last = y; if (y - last <= r) o[y * w + x] = true; }
            last = 1_000_000;
            for (var y = h - 1; y >= 0; y--) { if (tmp[y * w + x]) last = y; if (last - y <= r) o[y * w + x] = true; }
        }
        return o;
    }

    static float[] ToFloat(byte[] rgba, int n)
    {
        var o = new float[n * 3];
        for (var i = 0; i < n; i++) { o[i * 3] = rgba[i * 4]; o[i * 3 + 1] = rgba[i * 4 + 1]; o[i * 3 + 2] = rgba[i * 4 + 2]; }
        return o;
    }

    static byte[] FromFloat(float[] img, int n)
    {
        var o = new byte[n * 4];
        for (var i = 0; i < n; i++)
        {
            o[i * 4] = (byte)Math.Clamp((int)Math.Round(img[i * 3]), 0, 255);
            o[i * 4 + 1] = (byte)Math.Clamp((int)Math.Round(img[i * 3 + 1]), 0, 255);
            o[i * 4 + 2] = (byte)Math.Clamp((int)Math.Round(img[i * 3 + 2]), 0, 255);
            o[i * 4 + 3] = 255;
        }
        return o;
    }
}
