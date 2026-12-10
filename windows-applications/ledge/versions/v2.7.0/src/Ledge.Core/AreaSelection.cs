using SkiaSharp;

namespace Ledge.Core;

// =====================================================================================================
//  Screen selections made of several shapes (rectangle, ellipse, polygon by points, free-hand lasso),
//  each adding to or cutting from what came before, like the selection tools of photo editors.
//  Coordinates are physical screen pixels. Also: cutting the selected pixels out of a capture,
//  straightening a 4-point selection (perspective) and finding the skew of text (for OCR).
// =====================================================================================================

public enum SelShapeKind { Rectangle, Ellipse, Polygon, Lasso }
public enum SelOp { Add, Subtract }

public readonly record struct SelPoint(double X, double Y);
public readonly record struct PxBox(int X, int Y, int W, int H)
{
    public int Right => X + W;
    public int Bottom => Y + H;
    public bool IsEmpty => W <= 0 || H <= 0;
}

public sealed class SelShape
{
    public SelShapeKind Kind { get; set; }
    public SelOp Op { get; set; }
    /// <summary>Rectangle / ellipse: two opposite corners. Polygon / lasso: the points in order (closed automatically).</summary>
    public List<SelPoint> Points { get; set; } = new();

    public static SelShape Rect(double x1, double y1, double x2, double y2, SelOp op = SelOp.Add) =>
        new() { Kind = SelShapeKind.Rectangle, Op = op, Points = { new(x1, y1), new(x2, y2) } };
    public static SelShape Ellipse(double x1, double y1, double x2, double y2, SelOp op = SelOp.Add) =>
        new() { Kind = SelShapeKind.Ellipse, Op = op, Points = { new(x1, y1), new(x2, y2) } };
    public static SelShape Poly(IEnumerable<SelPoint> pts, SelOp op = SelOp.Add, bool lasso = false) =>
        new() { Kind = lasso ? SelShapeKind.Lasso : SelShapeKind.Polygon, Op = op, Points = pts.ToList() };

    public SelShape Clone() => new() { Kind = Kind, Op = Op, Points = Points.ToList() };

    /// <summary>True when the shape covers an area (a rectangle or ellipse at least 2 px each way, a polygon with 3+ points).</summary>
    public bool IsValid
    {
        get
        {
            if (Kind is SelShapeKind.Rectangle or SelShapeKind.Ellipse)
                return Points.Count == 2 && Math.Abs(Points[0].X - Points[1].X) >= 2 && Math.Abs(Points[0].Y - Points[1].Y) >= 2;
            return Points.Count >= 3 && Math.Abs(SignedArea(Points)) >= 4;
        }
    }

    /// <summary>The outline as a polygon (ellipses become <paramref name="segments"/> points).</summary>
    public IReadOnlyList<SelPoint> Outline(int segments = 72)
    {
        switch (Kind)
        {
            case SelShapeKind.Rectangle:
            {
                var (a, b) = (Points[0], Points[1]);
                return new[] { new SelPoint(a.X, a.Y), new SelPoint(b.X, a.Y), new SelPoint(b.X, b.Y), new SelPoint(a.X, b.Y) };
            }
            case SelShapeKind.Ellipse:
            {
                var (a, b) = (Points[0], Points[1]);
                double cx = (a.X + b.X) / 2, cy = (a.Y + b.Y) / 2, rx = Math.Abs(b.X - a.X) / 2, ry = Math.Abs(b.Y - a.Y) / 2;
                var list = new SelPoint[segments];
                for (var i = 0; i < segments; i++)
                {
                    var t = 2 * Math.PI * i / segments;
                    list[i] = new SelPoint(cx + rx * Math.Cos(t), cy + ry * Math.Sin(t));
                }
                return list;
            }
            default: return Points;
        }
    }

    public (double X, double Y, double R, double B) Extent()
    {
        var o = Outline();
        return (o.Min(p => p.X), o.Min(p => p.Y), o.Max(p => p.X), o.Max(p => p.Y));
    }

    public void Move(double dx, double dy)
    {
        for (var i = 0; i < Points.Count; i++) Points[i] = new SelPoint(Points[i].X + dx, Points[i].Y + dy);
    }

    /// <summary>Is the point inside (even-odd rule for polygons, so a crossing lasso behaves like photo editors)?</summary>
    public bool Contains(double x, double y)
    {
        switch (Kind)
        {
            case SelShapeKind.Rectangle:
            {
                var (a, b) = (Points[0], Points[1]);
                return x >= Math.Min(a.X, b.X) && x <= Math.Max(a.X, b.X) && y >= Math.Min(a.Y, b.Y) && y <= Math.Max(a.Y, b.Y);
            }
            case SelShapeKind.Ellipse:
            {
                var (a, b) = (Points[0], Points[1]);
                double cx = (a.X + b.X) / 2, cy = (a.Y + b.Y) / 2, rx = Math.Abs(b.X - a.X) / 2, ry = Math.Abs(b.Y - a.Y) / 2;
                if (rx <= 0 || ry <= 0) return false;
                var dx = (x - cx) / rx; var dy = (y - cy) / ry;
                return dx * dx + dy * dy <= 1;
            }
            default:
            {
                var inside = false;
                var p = Points;
                for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
                    if ((p[i].Y > y) != (p[j].Y > y) && x < (p[j].X - p[i].X) * (y - p[i].Y) / (p[j].Y - p[i].Y) + p[i].X) inside = !inside;
                return inside;
            }
        }
    }

    public static double SignedArea(IReadOnlyList<SelPoint> p)
    {
        double a = 0;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += (p[j].X + p[i].X) * (p[j].Y - p[i].Y);
        return a / 2;
    }

    /// <summary>Fills this shape's pixels into the mask (pixel centres inside), set or cleared by its operation.</summary>
    internal void Rasterize(bool[] mask, PxBox area)
    {
        var poly = Outline();
        if (poly.Count < 3) return;
        var value = Op == SelOp.Add;
        var xs = new List<double>(16);
        var y0 = Math.Max(area.Y, (int)Math.Floor(poly.Min(p => p.Y)));
        var y1 = Math.Min(area.Bottom - 1, (int)Math.Ceiling(poly.Max(p => p.Y)));
        for (var y = y0; y <= y1; y++)
        {
            var cy = y + 0.5;
            xs.Clear();
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var (a, b) = (poly[i], poly[j]);
                if ((a.Y > cy) != (b.Y > cy)) xs.Add(a.X + (cy - a.Y) * (b.X - a.X) / (b.Y - a.Y));
            }
            xs.Sort();
            var row = (y - area.Y) * area.W;
            for (var k = 0; k + 1 < xs.Count; k += 2)
            {
                // pixel x is inside when its centre x+0.5 lies in [xs[k], xs[k+1])
                var from = Math.Max(area.X, (int)Math.Ceiling(xs[k] - 0.5));
                var to = Math.Min(area.Right - 1, (int)Math.Ceiling(xs[k + 1] - 0.5) - 1);
                for (var x = from; x <= to; x++) mask[row + x - area.X] = value;
            }
        }
    }
}

/// <summary>A selection: shapes applied in order (add, then cut away), within a limit (the screen).</summary>
public sealed class AreaSelection
{
    public List<SelShape> Shapes { get; } = new();
    public bool IsEmpty => !Shapes.Any(s => s.Op == SelOp.Add && s.IsValid);

    public AreaSelection() { }
    public AreaSelection(IEnumerable<SelShape> shapes) { Shapes.AddRange(shapes); }
    public static AreaSelection Of(params SelShape[] shapes) => new(shapes);

    public AreaSelection Clone() => new(Shapes.Select(s => s.Clone()));

    /// <summary>The rectangle that holds every added shape, clipped to <paramref name="limit"/>; empty if nothing is selected.</summary>
    public PxBox Extent(PxBox limit)
    {
        var adds = Shapes.Where(s => s.Op == SelOp.Add && s.IsValid).ToList();
        if (adds.Count == 0) return default;
        double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
        foreach (var e in adds.Select(s => s.Extent()))
        { l = Math.Min(l, e.X); t = Math.Min(t, e.Y); r = Math.Max(r, e.R); b = Math.Max(b, e.B); }
        var x0 = Math.Max(limit.X, (int)Math.Floor(l)); var y0 = Math.Max(limit.Y, (int)Math.Floor(t));
        var x1 = Math.Min(limit.Right, (int)Math.Ceiling(r)); var y1 = Math.Min(limit.Bottom, (int)Math.Ceiling(b));
        return x1 > x0 && y1 > y0 ? new PxBox(x0, y0, x1 - x0, y1 - y0) : default;
    }

    /// <summary>Which pixels of <paramref name="area"/> are selected (row by row).</summary>
    public bool[] Mask(PxBox area)
    {
        var mask = new bool[Math.Max(0, area.W * area.H)];
        if (mask.Length == 0) return mask;
        foreach (var s in Shapes) if (s.IsValid) s.Rasterize(mask, area);
        return mask;
    }

    public int SelectedPixels(PxBox limit)
    {
        var e = Extent(limit);
        return e.IsEmpty ? 0 : Mask(e).Count(v => v);
    }

    /// <summary>The separate selected areas (touching pixels belong together), each as its bounding box, in reading order
    /// (top to bottom, then left to right). Specks under <paramref name="minPixels"/> are ignored.</summary>
    public List<PxBox> Regions(PxBox limit, int minPixels = 16)
    {
        var e = Extent(limit);
        var result = new List<PxBox>();
        if (e.IsEmpty) return result;
        var mask = Mask(e);
        var seen = new bool[mask.Length];
        var stack = new Stack<int>();
        for (var start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || seen[start]) continue;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1, count = 0;
            stack.Push(start); seen[start] = true;
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                int x = i % e.W, y = i / e.W;
                count++;
                if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y;
                if (x > 0 && mask[i - 1] && !seen[i - 1]) { seen[i - 1] = true; stack.Push(i - 1); }
                if (x < e.W - 1 && mask[i + 1] && !seen[i + 1]) { seen[i + 1] = true; stack.Push(i + 1); }
                if (y > 0 && mask[i - e.W] && !seen[i - e.W]) { seen[i - e.W] = true; stack.Push(i - e.W); }
                if (y < e.H - 1 && mask[i + e.W] && !seen[i + e.W]) { seen[i + e.W] = true; stack.Push(i + e.W); }
            }
            if (count >= minPixels) result.Add(new PxBox(e.X + minX, e.Y + minY, maxX - minX + 1, maxY - minY + 1));
        }
        // reading order: rows of regions whose tops are close, then left to right
        return result.OrderBy(r => r.Y / 24).ThenBy(r => r.X).ToList();
    }

    /// <summary>The 4-point polygon that alone makes up a region, if any (straightened with perspective for OCR).</summary>
    public SelShape? QuadIn(PxBox region)
    {
        var inside = Shapes.Where(s => s.IsValid && s.Op == SelOp.Add).Where(s =>
        {
            var x = s.Extent();
            return x.X < region.Right && x.R > region.X && x.Y < region.Bottom && x.B > region.Y;
        }).ToList();
        return inside.Count == 1 && inside[0].Kind == SelShapeKind.Polygon && inside[0].Points.Count == 4 && !Shapes.Any(s => s.Op == SelOp.Subtract) ? inside[0] : null;
    }
}

/// <summary>Pixels of a selection, a perspective straightening of 4 corners and text skew detection.</summary>
public static class SelectionImaging
{
    /// <summary>The part of <paramref name="full"/> (whose top-left is at <paramref name="originX"/>,<paramref name="originY"/> on
    /// screen) inside <paramref name="box"/>, with unselected pixels replaced by <paramref name="outside"/> (transparent for screenshots,
    /// white for OCR).</summary>
    public static SKBitmap Cut(SKBitmap full, int originX, int originY, AreaSelection sel, PxBox box, SKColor outside)
    {
        var dst = Screenshots.Crop(full, box.X - originX, box.Y - originY, box.W, box.H);
        var mask = sel.Mask(box);
        if (mask.All(v => v)) return dst;
        var px = dst.Pixels;
        for (var i = 0; i < px.Length; i++) if (!mask[i]) px[i] = outside;
        dst.Pixels = px;
        return dst;
    }

    /// <summary>Straightens the quadrilateral <paramref name="quad"/> (corners in <paramref name="src"/> coordinates, in the
    /// order: the text's top-left, top-right, bottom-right, bottom-left) into an upright rectangle.</summary>
    public static SKBitmap Straighten(SKBitmap src, IReadOnlyList<SelPoint> quad)
    {
        if (quad.Count != 4) throw new ArgumentException("Four corners are needed.");
        static double D(SelPoint a, SelPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
        var w = Math.Max(4, (int)Math.Round((D(quad[0], quad[1]) + D(quad[3], quad[2])) / 2));
        var h = Math.Max(4, (int)Math.Round((D(quad[0], quad[3]) + D(quad[1], quad[2])) / 2));
        var m = Homography(quad, new[] { new SelPoint(0, 0), new SelPoint(w, 0), new SelPoint(w, h), new SelPoint(0, h) });
        var dst = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var c = new SKCanvas(dst);
        c.Clear(SKColors.White);
        c.SetMatrix(m);
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        c.DrawBitmap(src, 0, 0, paint);
        return dst;
    }

    /// <summary>The perspective matrix taking the four <paramref name="from"/> points to the four <paramref name="to"/> points.</summary>
    public static SKMatrix Homography(IReadOnlyList<SelPoint> from, IReadOnlyList<SelPoint> to)
    {
        var a = new double[8, 9];
        for (var i = 0; i < 4; i++)
        {
            double x = from[i].X, y = from[i].Y, u = to[i].X, v = to[i].Y;
            double[] r1 = { x, y, 1, 0, 0, 0, -u * x, -u * y, u };
            double[] r2 = { 0, 0, 0, x, y, 1, -v * x, -v * y, v };
            for (var k = 0; k < 9; k++) { a[2 * i, k] = r1[k]; a[2 * i + 1, k] = r2[k]; }
        }
        // Gaussian elimination with partial pivoting
        for (var col = 0; col < 8; col++)
        {
            var piv = col;
            for (var r = col + 1; r < 8; r++) if (Math.Abs(a[r, col]) > Math.Abs(a[piv, col])) piv = r;
            if (Math.Abs(a[piv, col]) < 1e-12) throw new ArgumentException("Those corners don't make an area.");
            for (var k = 0; k < 9; k++) (a[col, k], a[piv, k]) = (a[piv, k], a[col, k]);
            for (var r = 0; r < 8; r++)
            {
                if (r == col) continue;
                var f = a[r, col] / a[col, col];
                for (var k = col; k < 9; k++) a[r, k] -= f * a[col, k];
            }
        }
        var h = new double[8];
        for (var i = 0; i < 8; i++) h[i] = a[i, 8] / a[i, i];
        return new SKMatrix((float)h[0], (float)h[1], (float)h[2], (float)h[3], (float)h[4], (float)h[5], (float)h[6], (float)h[7], 1f);
    }

    /// <summary>The angle (degrees, −45…45) the text lines are tilted by, from where the dark (or light, on dark
    /// backgrounds) pixels line up best. 0 when there's too little text to tell.</summary>
    public static double SkewAngle(SKBitmap bmp)
    {
        var pts = InkPoints(bmp, 30000);
        if (pts.Count < 50) return 0;
        double Score(double deg)
        {
            var t = deg * Math.PI / 180; double s = Math.Sin(t), c = Math.Cos(t);
            var bins = new Dictionary<int, int>();
            foreach (var (x, y) in pts)
            {
                var k = (int)Math.Floor(y * c - x * s);
                bins[k] = bins.TryGetValue(k, out var n) ? n + 1 : 1;
            }
            double sum = 0; foreach (var n in bins.Values) sum += (double)n * n;
            return sum;
        }
        double best = 0, bestScore = Score(0);
        for (var d = -45.0; d <= 45; d += 1)
        { var sc = Score(d); if (sc > bestScore * 1.0001) { bestScore = sc; best = d; } }
        var centre = best;
        for (var d = centre - 1; d <= centre + 1; d += 0.1)
        { var sc = Score(d); if (sc > bestScore) { bestScore = sc; best = d; } }
        return Math.Round(best, 1);
    }

    /// <summary>Coordinates of "ink" pixels (the minority tone after an Otsu threshold), at most <paramref name="max"/>.</summary>
    static List<(int X, int Y)> InkPoints(SKBitmap bmp, int max)
    {
        var w = bmp.Width; var h = bmp.Height;
        var step = Math.Max(1, (int)Math.Sqrt((double)w * h / 400_000));
        var lum = new List<(int X, int Y, byte L)>();
        var hist = new int[256];
        for (var y = 0; y < h; y += step)
            for (var x = 0; x < w; x += step)
            {
                var c = bmp.GetPixel(x, y);
                if (c.Alpha < 128) continue;
                var l = (byte)((c.Red * 299 + c.Green * 587 + c.Blue * 114) / 1000);
                hist[l]++; lum.Add((x, y, l));
            }
        if (lum.Count == 0) return new();
        // Otsu
        long total = lum.Count; double sumAll = 0; for (var i = 0; i < 256; i++) sumAll += i * (double)hist[i];
        double sumB = 0, wB = 0, maxVar = -1; var thr = 128;
        for (var i = 0; i < 256; i++)
        {
            wB += hist[i]; if (wB == 0) continue;
            var wF = total - wB; if (wF == 0) break;
            sumB += i * (double)hist[i];
            var mB = sumB / wB; var mF = (sumAll - sumB) / wF;
            var v = wB * wF * (mB - mF) * (mB - mF);
            if (v > maxVar) { maxVar = v; thr = i; }
        }
        var dark = lum.Count(p => p.L <= thr);
        var inkIsDark = dark <= lum.Count - dark;
        var ink = lum.Where(p => inkIsDark ? p.L <= thr : p.L > thr).Select(p => (p.X, p.Y)).ToList();
        if (ink.Count > max) { var k = (double)ink.Count / max; ink = Enumerable.Range(0, max).Select(i => ink[(int)(i * k)]).ToList(); }
        return ink;
    }

    /// <summary>Rotates by <paramref name="degrees"/> (clockwise positive, like the screen) on a canvas big enough for the result.</summary>
    public static SKBitmap Rotate(SKBitmap src, double degrees, SKColor background)
    {
        var t = degrees * Math.PI / 180;
        double s = Math.Abs(Math.Sin(t)), c = Math.Abs(Math.Cos(t));
        var w = (int)Math.Ceiling(src.Width * c + src.Height * s);
        var h = (int)Math.Ceiling(src.Width * s + src.Height * c);
        var dst = new SKBitmap(Math.Max(1, w), Math.Max(1, h), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var cv = new SKCanvas(dst);
        cv.Clear(background);
        cv.Translate(w / 2f, h / 2f);
        cv.RotateDegrees((float)degrees);
        cv.Translate(-src.Width / 2f, -src.Height / 2f);
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        cv.DrawBitmap(src, 0, 0, paint);
        return dst;
    }

    /// <summary>Straightens tilted text: finds the skew and rotates it level (no change under half a degree).</summary>
    public static SKBitmap Deskew(SKBitmap src, out double angle)
    {
        angle = SkewAngle(src);
        return Math.Abs(angle) < 0.5 ? src.Copy() : Rotate(src, -angle, SKColors.White);
    }
}
