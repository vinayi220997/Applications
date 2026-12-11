using SkiaSharp;

namespace Ledge.Core;

public enum ImageFilter { None, Grayscale, Sepia, Invert, Vivid, Cool, Warm }

/// <summary>
/// Everything the editing canvas does, as one immutable state. Applying it is deterministic, so the preview (on a
/// smaller copy) and the saved file (full size) match, and undo is just a stack of states.
/// Order: 90° turns and flips → straighten and skew (free transform) → perspective crop → crop → resize → colour.
/// </summary>
public sealed record ImageEditState
{
    /// <summary>Quarter turns clockwise (0–3).</summary>
    public int Turns { get; init; }
    public bool FlipH { get; init; }
    public bool FlipV { get; init; }
    /// <summary>Free rotation in degrees (-45…45).</summary>
    public float Angle { get; init; }
    /// <summary>Free transform: horizontal and vertical skew (-0.5…0.5) and stretch (0.5…2).</summary>
    public float SkewX { get; init; }
    public float SkewY { get; init; }
    public float StretchX { get; init; } = 1;
    public float StretchY { get; init; } = 1;
    /// <summary>Perspective crop: four corners (fractions of the transformed picture) straightened into a rectangle; null = none.</summary>
    public PerspQuad? Perspective { get; init; }
    /// <summary>Crop rectangle as fractions (0…1) of the picture after transform and perspective; null = whole picture.</summary>
    public SKRect? Crop { get; init; }
    /// <summary>Output size in pixels after cropping (null = unchanged).</summary>
    public int? ResizeW { get; init; }
    public int? ResizeH { get; init; }
    /// <summary>-100…100 each.</summary>
    public float Brightness { get; init; }
    public float Contrast { get; init; }
    public float Saturation { get; init; }
    public float Warmth { get; init; }
    public ImageFilter Filter { get; init; }
    /// <summary>The layers drawn on top (a <see cref="LayerDoc"/> as JSON; empty = none). Part of the state so one
    /// undo history covers picture edits and layers.</summary>
    public string Layers { get; init; } = "";

    public bool IsIdentity => this == new ImageEditState();
    public bool HasGeometry => Turns % 4 != 0 || FlipH || FlipV || Angle != 0 || SkewX != 0 || SkewY != 0 || StretchX != 1 || StretchY != 1;
}

/// <summary>Four corners as fractions (0…1): top-left, top-right, bottom-right, bottom-left.</summary>
public readonly record struct PerspQuad(SKPoint TL, SKPoint TR, SKPoint BR, SKPoint BL)
{
    public static PerspQuad Full => new(new SKPoint(0, 0), new SKPoint(1, 0), new SKPoint(1, 1), new SKPoint(0, 1));
    public SKPoint[] Points => new[] { TL, TR, BR, BL };
    public PerspQuad With(int index, SKPoint p) => index switch { 0 => this with { TL = p }, 1 => this with { TR = p }, 2 => this with { BR = p }, _ => this with { BL = p } };
    public bool IsFull => this == Full;

    /// <summary>Corners in pixels for a picture of w×h.</summary>
    public SKPoint[] Pixels(int w, int h) => Points.Select(p => new SKPoint(Math.Clamp(p.X, 0, 1) * w, Math.Clamp(p.Y, 0, 1) * h)).ToArray();

    /// <summary>The straightened size: the longer of each pair of opposite edges.</summary>
    public SKSizeI OutputSize(int w, int h)
    {
        var q = Pixels(w, h);
        static float D(SKPoint a, SKPoint b) => SKPoint.Distance(a, b);
        var ow = Math.Max(D(q[0], q[1]), D(q[3], q[2]));
        var oh = Math.Max(D(q[0], q[3]), D(q[1], q[2]));
        return new SKSizeI(Math.Max(1, (int)Math.Round(ow)), Math.Max(1, (int)Math.Round(oh)));
    }

    /// <summary>True when the corners make a convex shape, clockwise from the top-left (no crossed, folded or mirrored corners).</summary>
    public bool IsConvex
    {
        get
        {
            var p = Points;
            for (var i = 0; i < 4; i++)
            {
                var a = p[i]; var b = p[(i + 1) % 4]; var c = p[(i + 2) % 4];
                var cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
                if (cross <= 1e-6) return false;
            }
            return true;
        }
    }
}

/// <summary>Crop-box dragging: corner and edge handles, fixed ratios, and resizing from the centre.</summary>
public static class CropMath
{
    /// <summary>Ratio presets (width:height). Original and Custom are resolved by the caller.</summary>
    public static readonly (string Name, double? Ratio)[] Presets =
    {
        ("Free", null), ("Original", null), ("1:1", 1), ("4:3", 4 / 3.0), ("3:4", 3 / 4.0), ("16:9", 16 / 9.0), ("9:16", 9 / 16.0), ("3:2", 3 / 2.0), ("2:3", 2 / 3.0), ("Custom", null),
    };

    public static readonly string[] Handles = { "tl", "t", "tr", "r", "br", "b", "bl", "l" };

    // ------------------------------------------------------------ saved custom ratios

    public const int MaxRatioSide = 1000;

    static int Gcd(int a, int b) { while (b != 0) (a, b) = (b, a % b); return Math.Abs(a); }

    /// <summary>The ratio's name: the two numbers as typed, "W:H" (21 × 9 → "21:9").</summary>
    public static string RatioName(int w, int h) => $"{w}:{h}";

    /// <summary>The ratio in lowest terms, used to spot duplicates (6:8 is the same shape as 3:4).</summary>
    public static string Reduced(int w, int h)
    {
        var g = Math.Max(1, Gcd(w, h));
        return $"{w / g}:{h / g}";
    }

    /// <summary>Parses "W:H" (positive whole numbers up to <see cref="MaxRatioSide"/>), else null.</summary>
    public static (int W, int H)? ParseRatio(string? name)
    {
        var parts = (name ?? "").Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0].Trim(), out var w) || !int.TryParse(parts[1].Trim(), out var h)) return null;
        if (w < 1 || h < 1 || w > MaxRatioSide || h > MaxRatioSide) return null;
        return (w, h);
    }

    /// <summary>Adds W × H to the saved ratios. Fails (with a reason) for bad numbers, a predefined ratio or one already
    /// saved (compared in lowest terms, so 6 × 8 counts as 3:4); then <paramref name="name"/> is the existing one.</summary>
    public static bool TryAddRatio(List<string> saved, int w, int h, out string name, out string? error)
    {
        name = ""; error = null;
        if (w < 1 || h < 1 || w > MaxRatioSide || h > MaxRatioSide) { error = $"Width and height must be whole numbers from 1 to {MaxRatioSide}."; return false; }
        name = RatioName(w, h);
        var key = Reduced(w, h);
        var builtIn = Presets.FirstOrDefault(p => ParseRatio(p.Name) is { } r && Reduced(r.W, r.H) == key).Name;
        if (builtIn != null) { error = builtIn == name ? $"{name} is already a built-in ratio." : $"{name} is the same shape as the built-in {builtIn}."; name = builtIn; return false; }
        var existing = saved.FirstOrDefault(s => ParseRatio(s) is { } r && Reduced(r.W, r.H) == key);
        if (existing != null) { error = existing == name ? $"{name} is already saved." : $"{name} is the same shape as {existing}, which is already saved."; name = existing; return false; }
        saved.Add(name);
        return true;
    }

    /// <summary>Keeps only valid, distinct, non-built-in ratios (for loading a hand-edited settings file).</summary>
    public static List<string> CleanRatios(IEnumerable<string>? saved)
    {
        var o = new List<string>();
        foreach (var s in saved ?? Array.Empty<string>())
            if (ParseRatio(s) is { } r) TryAddRatio(o, r.W, r.H, out _, out _);
        return o;
    }

    /// <summary>The box after dragging <paramref name="handle"/> by (dx, dy) (fractions). <paramref name="ratio"/> is width/height
    /// in fraction space (null = free). <paramref name="fromCenter"/> (Alt) resizes symmetrically around the centre.</summary>
    public static SKRect Drag(SKRect s, string handle, float dx, float dy, float? ratio, bool fromCenter, float min = 0.02f)
    {
        bool hx = handle.Contains('l') || handle.Contains('r');
        bool hy = handle.Contains('t') || handle.Contains('b');
        // anchor per axis: +1 grows right/down from the left/top edge, -1 grows left/up from the right/bottom edge, 0 = around the centre
        int ax = !hx ? 0 : fromCenter ? 0 : handle.Contains('r') ? 1 : -1;
        int ay = !hy ? 0 : fromCenter ? 0 : handle.Contains('b') ? 1 : -1;
        float w = s.Width, h = s.Height;
        if (hx) w += (handle.Contains('r') ? dx : -dx) * (fromCenter ? 2 : 1);
        if (hy) h += (handle.Contains('b') ? dy : -dy) * (fromCenter ? 2 : 1);
        if (ratio is { } r && r > 0)
        {
            if (hx && hy) { if (w / r >= h) h = w / r; else w = h * r; }
            else if (hx) h = w / r;
            else if (hy) w = h * r;
        }
        w = Math.Max(min, w); h = Math.Max(min, h);
        float anchorX = ax == 1 ? s.Left : ax == -1 ? s.Right : s.MidX;
        float anchorY = ay == 1 ? s.Top : ay == -1 ? s.Bottom : s.MidY;
        bool freeX = ratio == null && !hx, freeY = ratio == null && !hy; // untouched axis keeps its edges
        float maxW = freeX ? 1 : ax == 1 ? 1 - anchorX : ax == -1 ? anchorX : 2 * Math.Min(anchorX, 1 - anchorX);
        float maxH = freeY ? 1 : ay == 1 ? 1 - anchorY : ay == -1 ? anchorY : 2 * Math.Min(anchorY, 1 - anchorY);
        if (w > maxW) { w = maxW; if (ratio is { } r1) h = w / r1; }
        if (h > maxH) { h = maxH; if (ratio is { } r2) w = h * r2; }
        float left = freeX ? s.Left : ax == 1 ? anchorX : ax == -1 ? anchorX - w : anchorX - w / 2;
        float top = freeY ? s.Top : ay == 1 ? anchorY : ay == -1 ? anchorY - h : anchorY - h / 2;
        if (freeX) w = s.Width;
        if (freeY) h = s.Height;
        return SKRect.Create(left, top, w, h);
    }

    /// <summary>Which handle (or "move" / null) is under point (px, py) for a box r drawn in pixels; tolerance in pixels.</summary>
    public static string? HitTest(SKRect r, float px, float py, float tol = 10)
    {
        bool nx(float x) => Math.Abs(px - x) <= tol; bool ny(float y) => Math.Abs(py - y) <= tol;
        bool inX = px >= r.Left - tol && px <= r.Right + tol, inY = py >= r.Top - tol && py <= r.Bottom + tol;
        if (nx(r.Left) && ny(r.Top)) return "tl";
        if (nx(r.Right) && ny(r.Top)) return "tr";
        if (nx(r.Right) && ny(r.Bottom)) return "br";
        if (nx(r.Left) && ny(r.Bottom)) return "bl";
        if (ny(r.Top) && inX) return "t";
        if (ny(r.Bottom) && inX) return "b";
        if (nx(r.Left) && inY) return "l";
        if (nx(r.Right) && inY) return "r";
        return r.Contains(px, py) ? "move" : null;
    }
}

public static class ImageEdit
{
    /// <summary>The geometric matrix (turns, flips, angle, skew, stretch) around the picture's centre.</summary>
    public static SKMatrix GeometryMatrix(ImageEditState s, int w, int h)
    {
        var m = SKMatrix.CreateTranslation(-w / 2f, -h / 2f);
        m = m.PostConcat(SKMatrix.CreateScale(s.FlipH ? -1 : 1, s.FlipV ? -1 : 1));
        m = m.PostConcat(SKMatrix.CreateScale(Math.Clamp(s.StretchX, 0.1f, 10), Math.Clamp(s.StretchY, 0.1f, 10)));
        m = m.PostConcat(SKMatrix.CreateSkew(Math.Clamp(s.SkewX, -1, 1), Math.Clamp(s.SkewY, -1, 1)));
        m = m.PostConcat(SKMatrix.CreateRotationDegrees(((s.Turns % 4 + 4) % 4) * 90 + s.Angle));
        return m;
    }

    /// <summary>Size of the picture after the geometric step and perspective crop (what the crop box is relative to).</summary>
    public static SKSizeI TransformedSize(ImageEditState s, int w, int h)
    {
        var g = GeometrySize(s, w, h);
        return s.Perspective is { IsFull: false } q ? q.OutputSize(g.Width, g.Height) : g;
    }

    /// <summary>Size after turns, flips, straighten and skew only.</summary>
    public static SKSizeI GeometrySize(ImageEditState s, int w, int h)
    {
        if (!s.HasGeometry) return new SKSizeI(w, h);
        var r = GeometryMatrix(s, w, h).MapRect(SKRect.Create(0, 0, w, h));
        return new SKSizeI(Math.Max(1, (int)Math.Ceiling(r.Width - 0.01f)), Math.Max(1, (int)Math.Ceiling(r.Height - 0.01f)));
    }

    public static SKBitmap Geometry(SKBitmap src, ImageEditState s)
    {
        if (!s.HasGeometry) return src.Copy();
        var size = GeometrySize(s, src.Width, src.Height);
        var outBmp = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var c = new SKCanvas(outBmp);
        c.Clear(SKColors.Transparent);
        var m = GeometryMatrix(s, src.Width, src.Height).PostConcat(SKMatrix.CreateTranslation(size.Width / 2f, size.Height / 2f));
        c.SetMatrix(m);
        // quarter turns, flips and whole-number stretches land on the pixel grid: draw them exactly, no blur
        var exact = s.Angle == 0 && s.SkewX == 0 && s.SkewY == 0 && s.StretchX == 1 && s.StretchY == 1;
        using var paint = new SKPaint { FilterQuality = exact ? SKFilterQuality.None : SKFilterQuality.High, IsAntialias = !exact };
        c.DrawBitmap(src, 0, 0, paint);
        return outBmp;
    }

    /// <summary>Straightens the quad of <paramref name="src"/> into a rectangle (perspective correction).</summary>
    public static SKBitmap Perspective(SKBitmap src, PerspQuad q)
    {
        var size = q.OutputSize(src.Width, src.Height);
        var m = Homography(q.Pixels(src.Width, src.Height), new[] { new SKPoint(0, 0), new SKPoint(size.Width, 0), new SKPoint(size.Width, size.Height), new SKPoint(0, size.Height) });
        var outBmp = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var c = new SKCanvas(outBmp);
        c.Clear(SKColors.Transparent);
        c.SetMatrix(m);
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        c.DrawBitmap(src, 0, 0, paint);
        return outBmp;
    }

    /// <summary>The 3×3 projective matrix mapping the four <paramref name="from"/> points onto the four <paramref name="to"/> points.</summary>
    public static SKMatrix Homography(SKPoint[] from, SKPoint[] to)
    {
        var a = new double[8, 9];
        for (var i = 0; i < 4; i++)
        {
            double x = from[i].X, y = from[i].Y, u = to[i].X, v = to[i].Y;
            var r = 2 * i;
            a[r, 0] = x; a[r, 1] = y; a[r, 2] = 1; a[r, 6] = -u * x; a[r, 7] = -u * y; a[r, 8] = u;
            a[r + 1, 3] = x; a[r + 1, 4] = y; a[r + 1, 5] = 1; a[r + 1, 6] = -v * x; a[r + 1, 7] = -v * y; a[r + 1, 8] = v;
        }
        // Gaussian elimination with partial pivoting
        for (var col = 0; col < 8; col++)
        {
            var piv = col;
            for (var r = col + 1; r < 8; r++) if (Math.Abs(a[r, col]) > Math.Abs(a[piv, col])) piv = r;
            if (Math.Abs(a[piv, col]) < 1e-12) throw new InvalidOperationException("The corners don't form a usable shape.");
            if (piv != col) for (var k = 0; k < 9; k++) (a[col, k], a[piv, k]) = (a[piv, k], a[col, k]);
            for (var r = 0; r < 8; r++)
            {
                if (r == col) continue;
                var f = a[r, col] / a[col, col];
                if (f == 0) continue;
                for (var k = col; k < 9; k++) a[r, k] -= f * a[col, k];
            }
        }
        var hm = new double[8];
        for (var i = 0; i < 8; i++) hm[i] = a[i, 8] / a[i, i];
        return new SKMatrix((float)hm[0], (float)hm[1], (float)hm[2], (float)hm[3], (float)hm[4], (float)hm[5], (float)hm[6], (float)hm[7], 1);
    }

    public static SKRectI CropPixels(SKRect crop, int w, int h)
    {
        var l = (int)Math.Round(Math.Clamp(crop.Left, 0, 1) * w);
        var t = (int)Math.Round(Math.Clamp(crop.Top, 0, 1) * h);
        var r = (int)Math.Round(Math.Clamp(crop.Right, 0, 1) * w);
        var b = (int)Math.Round(Math.Clamp(crop.Bottom, 0, 1) * h);
        if (r - l < 1) r = Math.Min(w, l + 1);
        if (b - t < 1) b = Math.Min(h, t + 1);
        return new SKRectI(l, t, r, b);
    }

    /// <summary>Applies the whole state. With <paramref name="skipResize"/> (for previews) the size step is left out.</summary>
    public static SKBitmap Apply(SKBitmap src, ImageEditState s, bool skipResize = false)
    {
        var cur = Geometry(src, s);
        if (s.Perspective is { IsFull: false } quad)
        {
            var straight = Perspective(cur, quad);
            cur.Dispose(); cur = straight;
        }
        if (s.Crop is { } crop && crop != SKRect.Create(0, 0, 1, 1))
        {
            var px = CropPixels(crop, cur.Width, cur.Height);
            var cropped = new SKBitmap(new SKImageInfo(px.Width, px.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            cur.ExtractSubset(cropped, px);
            var copy = cropped.Copy();
            cropped.Dispose(); cur.Dispose();
            cur = copy;
        }
        if (!skipResize && (s.ResizeW is > 0 || s.ResizeH is > 0))
        {
            var (tw, th) = ImageTools.TargetSize(cur.Width, cur.Height, s.ResizeW is > 0 ? s.ResizeW : null, s.ResizeH is > 0 ? s.ResizeH : null, null, s.ResizeW is not > 0 || s.ResizeH is not > 0);
            var r = ImageJobs.ResizeBitmap(cur, tw, th);
            cur.Dispose(); cur = r;
        }
        if (ColorMatrix(s) is { } cm)
        {
            var outBmp = new SKBitmap(new SKImageInfo(cur.Width, cur.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var c = new SKCanvas(outBmp))
            using (var paint = new SKPaint { ColorFilter = SKColorFilter.CreateColorMatrix(cm) })
            {
                c.Clear(SKColors.Transparent);
                c.DrawBitmap(cur, 0, 0, paint);
            }
            cur.Dispose(); cur = outBmp;
        }
        return cur;
    }

    /// <summary>Final size in pixels for a source of w×h.</summary>
    public static SKSizeI OutputSize(ImageEditState s, int w, int h)
    {
        var t = TransformedSize(s, w, h);
        var size = s.Crop is { } c ? CropPixels(c, t.Width, t.Height).Size : t;
        if (s.ResizeW is > 0 || s.ResizeH is > 0)
        {
            var (tw, th) = ImageTools.TargetSize(size.Width, size.Height, s.ResizeW is > 0 ? s.ResizeW : null, s.ResizeH is > 0 ? s.ResizeH : null, null, s.ResizeW is not > 0 || s.ResizeH is not > 0);
            return new SKSizeI(tw, th);
        }
        return size;
    }

    static float[] Mul(float[] a, float[] b)
    {
        // 4x5 colour matrices composed as 5x5 (b applied after a)
        var r = new float[20];
        for (var i = 0; i < 4; i++)
        for (var j = 0; j < 5; j++)
        {
            float v = 0;
            for (var k = 0; k < 4; k++) v += b[i * 5 + k] * a[k * 5 + j];
            if (j == 4) v += b[i * 5 + 4];
            r[i * 5 + j] = v;
        }
        return r;
    }

    static float[] Identity() => new float[] { 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0 };

    /// <summary>Skia colour matrix (offsets in 0–255) for the colour settings, or null when nothing changes colour.</summary>
    public static float[]? ColorMatrix(ImageEditState s)
    {
        if (s.Brightness == 0 && s.Contrast == 0 && s.Saturation == 0 && s.Warmth == 0 && s.Filter == ImageFilter.None) return null;
        var m = Identity();
        if (s.Brightness != 0)
        {
            var o = s.Brightness / 100f * 255 * 0.5f;
            m = Mul(m, new float[] { 1, 0, 0, 0, o, 0, 1, 0, 0, o, 0, 0, 1, 0, o, 0, 0, 0, 1, 0 });
        }
        if (s.Contrast != 0)
        {
            var c = s.Contrast >= 0 ? 1 + s.Contrast / 100f * 2 : 1 + s.Contrast / 100f;
            var o = 128 * (1 - c);
            m = Mul(m, new float[] { c, 0, 0, 0, o, 0, c, 0, 0, o, 0, 0, c, 0, o, 0, 0, 0, 1, 0 });
        }
        if (s.Saturation != 0) m = Mul(m, SaturationMatrix(1 + s.Saturation / 100f));
        if (s.Warmth != 0)
        {
            var w = s.Warmth / 100f * 30;
            m = Mul(m, new float[] { 1, 0, 0, 0, w, 0, 1, 0, 0, w * 0.3f, 0, 0, 1, 0, -w, 0, 0, 0, 1, 0 });
        }
        m = s.Filter switch
        {
            ImageFilter.Grayscale => Mul(m, SaturationMatrix(0)),
            ImageFilter.Sepia => Mul(m, new float[] { 0.393f, 0.769f, 0.189f, 0, 0, 0.349f, 0.686f, 0.168f, 0, 0, 0.272f, 0.534f, 0.131f, 0, 0, 0, 0, 0, 1, 0 }),
            ImageFilter.Invert => Mul(m, new float[] { -1, 0, 0, 0, 255, 0, -1, 0, 0, 255, 0, 0, -1, 0, 255, 0, 0, 0, 1, 0 }),
            ImageFilter.Vivid => Mul(m, SaturationMatrix(1.4f)),
            ImageFilter.Cool => Mul(m, new float[] { 0.95f, 0, 0, 0, -8, 0, 1, 0, 0, 0, 0, 0, 1.05f, 0, 12, 0, 0, 0, 1, 0 }),
            ImageFilter.Warm => Mul(m, new float[] { 1.06f, 0, 0, 0, 12, 0, 1, 0, 0, 4, 0, 0, 0.94f, 0, -8, 0, 0, 0, 1, 0 }),
            _ => m,
        };
        // Skia expects the offset column as 0…1, not 0…255
        for (var i = 4; i < 20; i += 5) m[i] /= 255f;
        return m;
    }

    static float[] SaturationMatrix(float s)
    {
        float lr = 0.2126f, lg = 0.7152f, lb = 0.0722f;
        float sr = (1 - s) * lr, sg = (1 - s) * lg, sb = (1 - s) * lb;
        return new[] { sr + s, sg, sb, 0, 0, sr, sg + s, sb, 0, 0, sr, sg, sb + s, 0, 0, 0, 0, 0, 1, 0f };
    }
}

/// <summary>Undo / redo for the editing canvas.</summary>
public sealed class EditHistory
{
    readonly Stack<ImageEditState> _undo = new(), _redo = new();
    public ImageEditState Current { get; private set; } = new();
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public void Push(ImageEditState next)
    {
        if (next == Current) return;
        _undo.Push(Current); Current = next; _redo.Clear();
    }
    public bool Undo() { if (!CanUndo) return false; _redo.Push(Current); Current = _undo.Pop(); return true; }
    public bool Redo() { if (!CanRedo) return false; _undo.Push(Current); Current = _redo.Pop(); return true; }
    public void Reset() => Push(new ImageEditState());
}
