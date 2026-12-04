using System.Text.Json;
using SkiaSharp;

namespace Ledge.Core;

// ---------------------------------------------------------------- one layer system for the editing canvas
//
// Layers sit on top of the edited picture (after crop, transform, resize and colour). Positions are fractions of the
// canvas (x of the width, y of the height) and lengths (font size, brush size, stroke width) are fractions of the
// canvas width, so the preview (small copy) and the saved file (full size) look the same. The original picture is
// never changed: everything here is drawn on a copy when previewing or exporting.

public enum LayerKind { Text, Brush, Line, Shape, Background, MagicEraser, Image }
public enum ShapeKind { Rectangle, RoundedRectangle, Circle, Ellipse, Triangle, Polygon, Star, Arrow, Diamond, Heart, SpeechBubble }
public enum BrushType { Round, Square, Highlighter, Spray }
public enum LineStyle { Solid, Dashed, Dotted, DashDot }
public enum LineCap { None, Arrow, Round, Square, Dot }
public enum TextAlign { Left, Center, Right }
public enum BackgroundMode { Remove, Blur, Color }

public sealed class BrushStroke
{
    /// <summary>x0, y0, x1, y1, … as canvas fractions.</summary>
    public List<float> Points { get; set; } = new();
    /// <summary>Diameter as a fraction of the canvas width.</summary>
    public float Size { get; set; } = 0.02f;
    public string Color { get; set; } = "#FFE53935";
    public float Opacity { get; set; } = 1;
    /// <summary>0 = very soft edge, 1 = hard edge.</summary>
    public float Hardness { get; set; } = 0.8f;
    public BrushType Type { get; set; } = BrushType.Round;
    /// <summary>Erases this layer's own paint (never the picture or other layers).</summary>
    public bool Eraser { get; set; }

    public BrushStroke Clone() => new() { Points = Points.ToList(), Size = Size, Color = Color, Opacity = Opacity, Hardness = Hardness, Type = Type, Eraser = Eraser };
}

public sealed class EditLayer
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "Layer";
    public LayerKind Kind { get; set; }
    public bool Visible { get; set; } = true;
    public bool Locked { get; set; }
    /// <summary>0…1 for the whole layer.</summary>
    public float Opacity { get; set; } = 1;

    // box (text, shape, magic eraser patch): centre x/y and width/height as canvas fractions, rotation in degrees
    public float X { get; set; } = 0.5f;
    public float Y { get; set; } = 0.5f;
    public float W { get; set; } = 0.3f;
    public float H { get; set; } = 0.2f;
    public float Rotation { get; set; }

    // text
    public string Text { get; set; } = "";
    public string FontFamily { get; set; } = "Segoe UI";
    /// <summary>Font size as a fraction of the canvas width.</summary>
    public float FontSize { get; set; } = 0.06f;
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public bool Underline { get; set; }
    public TextAlign Align { get; set; } = TextAlign.Center;
    public float LineSpacing { get; set; } = 1.2f;
    public float LetterSpacing { get; set; }
    /// <summary>Text colour, or fill colour for shapes.</summary>
    public string Color { get; set; } = "#FFFFFFFF";
    /// <summary>Text background box colour ("" = none).</summary>
    public string BackgroundColor { get; set; } = "";
    /// <summary>Outline (text) or stroke (line, shape) colour.</summary>
    public string StrokeColor { get; set; } = "#FF000000";
    /// <summary>Outline / stroke width as a fraction of the canvas width (0 = none).</summary>
    public float StrokeWidth { get; set; }

    // shape
    public ShapeKind Shape { get; set; }
    public float FillOpacity { get; set; } = 1;
    public float StrokeOpacity { get; set; } = 1;
    public bool Filled { get; set; } = true;
    public int Sides { get; set; } = 6;
    /// <summary>Corner radius for rounded rectangles, as a fraction of the shorter side (0…0.5).</summary>
    public float Corner { get; set; } = 0.15f;

    // line
    public float X1 { get; set; } = 0.3f;
    public float Y1 { get; set; } = 0.5f;
    public float X2 { get; set; } = 0.7f;
    public float Y2 { get; set; } = 0.5f;
    public LineStyle LineStyle { get; set; }
    public LineCap StartCap { get; set; }
    public LineCap EndCap { get; set; }

    // brush
    public List<BrushStroke> Strokes { get; set; } = new();

    // background
    public BackgroundMode Mode { get; set; }
    /// <summary>Blur strength as a fraction of the canvas width.</summary>
    public float Blur { get; set; } = 0.015f;
    /// <summary>Asset id of the subject mask (8-bit PNG: white = subject).</summary>
    public string MaskAsset { get; set; } = "";
    /// <summary>Edge softness, in % of the picture's longest side.</summary>
    public float Feather { get; set; } = 0.3f;

    // magic eraser: the rebuilt pixels (PNG with transparency) placed in the box (X/Y centre, W/H size)
    public string PatchAsset { get; set; } = "";
    /// <summary>Magic Eraser: the random seed used (Retry picks another).</summary>
    public int Seed { get; set; } = 1;
    /// <summary>Whether the layer can be moved, resized and rotated on the canvas.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsElement => Kind is LayerKind.Text or LayerKind.Brush or LayerKind.Line or LayerKind.Shape or LayerKind.Image;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CanRotate => Kind is LayerKind.Text or LayerKind.Shape or LayerKind.Image;

    public bool IsEditable => !Locked && Visible;
    public EditLayer Clone() { var c = (EditLayer)MemberwiseClone(); c.Strokes = Strokes.Select(s => s.Clone()).ToList(); return c; }
}

/// <summary>The layers of one picture plus their binary assets (masks, rebuilt patches).</summary>
public sealed class LayerDoc
{
    public const int CurrentVersion = 1;
    public int Version { get; set; } = CurrentVersion;
    /// <summary>Bottom first.</summary>
    public List<EditLayer> Layers { get; set; } = new();
    /// <summary>Asset id → PNG bytes. Assets never change once added (a change makes a new asset), so undo can share them.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Dictionary<string, byte[]> Assets { get; set; } = new();

    public string AddAsset(byte[] png)
    {
        var id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png))[..16].ToLowerInvariant();
        Assets[id] = png;
        return id;
    }

    public EditLayer? Find(string id) => Layers.FirstOrDefault(l => l.Id == id);

    public LayerDoc Clone() => new() { Version = Version, Layers = Layers.Select(l => l.Clone()).ToList(), Assets = Assets };

    public string ToJson() => JsonSerializer.Serialize(this, JsonStore.Options);
    public static LayerDoc FromJson(string json, Dictionary<string, byte[]> assets)
    {
        var d = JsonSerializer.Deserialize<LayerDoc>(json, JsonStore.Options) ?? new LayerDoc();
        d.Layers ??= new();
        d.Assets = assets;
        foreach (var l in d.Layers) { l.Strokes ??= new(); l.Name ??= "Layer"; }
        return d;
    }

    // ------------------------------------------------------------ editing operations

    public string UniqueName(string baseName)
    {
        var n = 1;
        while (Layers.Any(l => l.Name == $"{baseName} {n}")) n++;
        return $"{baseName} {n}";
    }

    /// <summary>Adds a layer: picture edits (background, magic eraser) go just above the picture and earlier picture
    /// edits; drawn elements go on top.</summary>
    public EditLayer Add(EditLayer l)
    {
        if (l.Kind is LayerKind.MagicEraser or LayerKind.Background)
        {
            var i = Layers.FindLastIndex(x => x.Kind is LayerKind.MagicEraser or LayerKind.Background);
            Layers.Insert(i + 1, l);
        }
        else Layers.Add(l);
        return l;
    }

    public bool Move(string id, int delta)
    {
        var i = Layers.FindIndex(l => l.Id == id); var j = i + delta;
        if (i < 0 || j < 0 || j >= Layers.Count) return false;
        var l = Layers[i]; Layers.RemoveAt(i); Layers.Insert(j, l);
        return true;
    }

    public EditLayer? Duplicate(string id, float offset = 0.02f)
    {
        var i = Layers.FindIndex(l => l.Id == id);
        if (i < 0) return null;
        var c = Layers[i].Clone();
        c.Id = Guid.NewGuid().ToString("N")[..10];
        c.Name = Layers[i].Name + " copy";
        c.Locked = false;
        LayerGeometry.Translate(c, offset, offset);
        Layers.Insert(i + 1, c);
        return c;
    }

    public bool Remove(string id) => Layers.RemoveAll(l => l.Id == id) > 0;
}

/// <summary>Where layers are and how they move, resize and rotate.</summary>
public static class LayerGeometry
{
    /// <summary>The layer's box in canvas pixels before rotation (null for an empty brush layer).</summary>
    public static SKRect? Bounds(EditLayer l, int w, int h)
    {
        switch (l.Kind)
        {
            case LayerKind.Line:
                return SKRect.Create(Math.Min(l.X1, l.X2) * w, Math.Min(l.Y1, l.Y2) * h, Math.Abs(l.X2 - l.X1) * w, Math.Abs(l.Y2 - l.Y1) * h);
            case LayerKind.Brush:
            {
                var pts = l.Strokes.Where(s => !s.Eraser).SelectMany(s => Enumerable.Range(0, s.Points.Count / 2).Select(i => (x: s.Points[2 * i], y: s.Points[2 * i + 1], r: s.Size / 2))).ToList();
                if (pts.Count == 0) return null;
                var r = pts.Max(p => p.r) * w;
                return new SKRect(pts.Min(p => p.x) * w - r, pts.Min(p => p.y) * h - r, pts.Max(p => p.x) * w + r, pts.Max(p => p.y) * h + r);
            }
            case LayerKind.Background:
                return SKRect.Create(0, 0, w, h);
            case LayerKind.Text:
            {
                var size = TextSize(l, w);
                return SKRect.Create(l.X * w - size.Width / 2, l.Y * h - size.Height / 2, size.Width, size.Height);
            }
            default:
                return SKRect.Create((l.X - l.W / 2) * w, (l.Y - l.H / 2) * h, l.W * w, l.H * h);
        }
    }

    /// <summary>True when canvas point (px, py) is on the layer (rotation taken into account, a little tolerance).</summary>
    public static bool Hit(EditLayer l, int w, int h, float px, float py, float tol = 6)
    {
        if (l.Kind == LayerKind.Line)
        {
            var a = new SKPoint(l.X1 * w, l.Y1 * h); var b = new SKPoint(l.X2 * w, l.Y2 * h);
            return DistToSegment(new SKPoint(px, py), a, b) <= Math.Max(tol, l.StrokeWidth * w / 2 + tol);
        }
        if (Bounds(l, w, h) is not { } r) return false;
        var p = Unrotate(l, r, px, py);
        r.Inflate(tol, tol);
        return r.Contains(p.X, p.Y);
    }

    public static SKPoint Unrotate(EditLayer l, SKRect r, float px, float py)
    {
        if (l.Rotation == 0) return new SKPoint(px, py);
        var m = SKMatrix.CreateRotationDegrees(-l.Rotation, r.MidX, r.MidY);
        return m.MapPoint(px, py);
    }

    static float DistToSegment(SKPoint p, SKPoint a, SKPoint b)
    {
        var ab = b - a; var len2 = ab.X * ab.X + ab.Y * ab.Y;
        if (len2 < 1e-6) return SKPoint.Distance(p, a);
        var t = Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / len2, 0, 1);
        return SKPoint.Distance(p, new SKPoint(a.X + ab.X * t, a.Y + ab.Y * t));
    }

    /// <summary>Moves the layer by (dx, dy) canvas fractions.</summary>
    public static void Translate(EditLayer l, float dx, float dy)
    {
        l.X += dx; l.Y += dy;
        l.X1 += dx; l.X2 += dx; l.Y1 += dy; l.Y2 += dy;
        foreach (var s in l.Strokes)
            for (var i = 0; i + 1 < s.Points.Count; i += 2) { s.Points[i] += dx; s.Points[i + 1] += dy; }
    }

    /// <summary>Scales the layer around its centre by (sx, sy). Text scales its font (uniformly, by the larger factor).</summary>
    public static void Scale(EditLayer l, float sx, float sy, int w, int h)
    {
        sx = Math.Clamp(sx, 0.05f, 20); sy = Math.Clamp(sy, 0.05f, 20);
        switch (l.Kind)
        {
            case LayerKind.Text:
                l.FontSize = Math.Clamp(l.FontSize * Math.Max(sx, sy), 0.004f, 1f);
                l.StrokeWidth *= Math.Max(sx, sy);
                break;
            case LayerKind.Line:
            {
                float cx = (l.X1 + l.X2) / 2, cy = (l.Y1 + l.Y2) / 2;
                l.X1 = cx + (l.X1 - cx) * sx; l.X2 = cx + (l.X2 - cx) * sx;
                l.Y1 = cy + (l.Y1 - cy) * sy; l.Y2 = cy + (l.Y2 - cy) * sy;
                break;
            }
            case LayerKind.Brush:
            {
                if (Bounds(l, w, h) is not { } r) return;
                float cx = r.MidX / w, cy = r.MidY / h;
                foreach (var s in l.Strokes)
                {
                    for (var i = 0; i + 1 < s.Points.Count; i += 2) { s.Points[i] = cx + (s.Points[i] - cx) * sx; s.Points[i + 1] = cy + (s.Points[i + 1] - cy) * sy; }
                    s.Size *= (sx + sy) / 2;
                }
                break;
            }
            default:
                l.W = Math.Max(0.002f, l.W * sx); l.H = Math.Max(0.002f, l.H * sy);
                break;
        }
    }

    // ------------------------------------------------------------ text measuring (shared with the renderer)

    public static SKTypeface Typeface(EditLayer l) =>
        SKTypeface.FromFamilyName(string.IsNullOrWhiteSpace(l.FontFamily) ? null : l.FontFamily,
            l.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal,
            l.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright) ?? SKTypeface.Default;

    public static string[] Lines(EditLayer l) => (string.IsNullOrEmpty(l.Text) ? " " : l.Text).Replace("\r\n", "\n").Split('\n');

    /// <summary>Text block size in pixels on a canvas <paramref name="w"/> wide (with its background padding).</summary>
    public static SKSize TextSize(EditLayer l, int w)
    {
        using var paint = TextPaint(l, w);
        var lines = Lines(l);
        var width = lines.Max(s => MeasureLine(paint, s, l.LetterSpacing * paint.TextSize));
        var lineH = paint.TextSize * l.LineSpacing;
        var pad = Padding(l, w);
        return new SKSize(width + 2 * pad, lineH * (lines.Length - 1) + paint.TextSize * 1.25f + 2 * pad);
    }

    public static float Padding(EditLayer l, int w) => string.IsNullOrEmpty(l.BackgroundColor) ? Math.Max(1, l.StrokeWidth * w) : l.FontSize * w * 0.3f;

    internal static SKPaint TextPaint(EditLayer l, int w) => new()
    {
        Typeface = Typeface(l), TextSize = Math.Max(1, l.FontSize * w), IsAntialias = true, SubpixelText = true,
    };

    internal static float MeasureLine(SKPaint p, string s, float letterSpacing) =>
        s.Length == 0 ? 0 : p.MeasureText(s) + letterSpacing * Math.Max(0, s.Length - 1);
}

/// <summary>Draws layers onto a copy of the edited picture.</summary>
public static class LayerRenderer
{
    public static SKColor ParseColor(string? c, SKColor fallback)
    {
        if (string.IsNullOrWhiteSpace(c)) return fallback;
        return SKColor.TryParse(c, out var col) ? col : fallback;
    }

    /// <summary>The picture with every visible layer drawn in order. <paramref name="upTo"/> limits it to the layers
    /// below that index (used by Magic Eraser, which works on the picture plus earlier picture edits).</summary>
    public static SKBitmap Render(SKBitmap picture, LayerDoc doc, int? upTo = null, string? onlyLayer = null)
    {
        var w = picture.Width; var h = picture.Height;
        var cur = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(cur)) { c.Clear(SKColors.Transparent); c.DrawBitmap(picture, 0, 0); }
        var n = Math.Min(upTo ?? doc.Layers.Count, doc.Layers.Count);
        for (var i = 0; i < n; i++)
        {
            var l = doc.Layers[i];
            if (!l.Visible || (onlyLayer != null && l.Id != onlyLayer)) continue;
            if (l.Kind == LayerKind.Background)
            {
                var next = ApplyBackground(cur, l, doc);
                if (next != null) { cur.Dispose(); cur = next; }
                continue;
            }
            using var c = new SKCanvas(cur);
            DrawLayer(c, l, doc, w, h);
        }
        return cur;
    }

    /// <summary>One layer alone on a transparent canvas (thumbnails in the Layers panel).</summary>
    public static SKBitmap RenderAlone(EditLayer l, LayerDoc doc, int w, int h)
    {
        var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var c = new SKCanvas(bmp);
        c.Clear(SKColors.Transparent);
        if (l.Kind == LayerKind.Background)
        {
            if (Mask(doc, l, w, h) is { } m) using (m) { using var p = new SKPaint { Color = new SKColor(0, 120, 212, 160) }; c.DrawBitmap(m, 0, 0, p); }
            return bmp;
        }
        var v = l.Visible; l.Visible = true;
        try { DrawLayer(c, l, doc, w, h); } finally { l.Visible = v; }
        return bmp;
    }

    public static void DrawLayer(SKCanvas c, EditLayer l, LayerDoc doc, int w, int h)
    {
        var alpha = (byte)Math.Round(Math.Clamp(l.Opacity, 0, 1) * 255);
        if (alpha == 0) return;
        using var layerPaint = new SKPaint { Color = SKColors.White.WithAlpha(alpha) };
        c.SaveLayer(layerPaint);
        try
        {
            switch (l.Kind)
            {
                case LayerKind.Text: DrawText(c, l, w, h); break;
                case LayerKind.Brush: DrawBrush(c, l, w, h); break;
                case LayerKind.Line: DrawLine(c, l, w, h); break;
                case LayerKind.Shape: DrawShape(c, l, w, h); break;
                case LayerKind.MagicEraser: case LayerKind.Image: DrawPatch(c, l, doc, w, h); break;
            }
        }
        finally { c.Restore(); }
    }

    // ------------------------------------------------------------ text

    static void DrawText(SKCanvas c, EditLayer l, int w, int h)
    {
        using var paint = LayerGeometry.TextPaint(l, w);
        var size = LayerGeometry.TextSize(l, w);
        var box = SKRect.Create(l.X * w - size.Width / 2, l.Y * h - size.Height / 2, size.Width, size.Height);
        c.Save();
        if (l.Rotation != 0) c.RotateDegrees(l.Rotation, box.MidX, box.MidY);
        if (!string.IsNullOrEmpty(l.BackgroundColor))
        {
            using var bg = new SKPaint { Color = ParseColor(l.BackgroundColor, SKColors.Black), IsAntialias = true };
            c.DrawRoundRect(box, paint.TextSize * 0.15f, paint.TextSize * 0.15f, bg);
        }
        var pad = LayerGeometry.Padding(l, w);
        var lineH = paint.TextSize * l.LineSpacing;
        var spacing = l.LetterSpacing * paint.TextSize;
        var y = box.Top + pad + paint.TextSize; // first baseline
        var stroke = l.StrokeWidth * w;
        foreach (var line in LayerGeometry.Lines(l))
        {
            var lw = LayerGeometry.MeasureLine(paint, line, spacing);
            var x = l.Align switch { TextAlign.Left => box.Left + pad, TextAlign.Right => box.Right - pad - lw, _ => box.MidX - lw / 2 };
            if (stroke > 0)
            {
                paint.Style = SKPaintStyle.Stroke; paint.StrokeWidth = stroke * 2; paint.StrokeJoin = SKStrokeJoin.Round;
                paint.Color = ParseColor(l.StrokeColor, SKColors.Black);
                DrawLine(c, line, x, y, paint, spacing);
            }
            paint.Style = SKPaintStyle.Fill;
            paint.Color = ParseColor(l.Color, SKColors.White);
            DrawLine(c, line, x, y, paint, spacing);
            if (l.Underline && lw > 0)
            {
                using var u = new SKPaint { Color = paint.Color, StrokeWidth = Math.Max(1, paint.TextSize / 14), IsAntialias = true };
                var uy = y + paint.TextSize * 0.12f;
                c.DrawLine(x, uy, x + lw, uy, u);
            }
            y += lineH;
        }
        c.Restore();
    }

    static void DrawLine(SKCanvas c, string s, float x, float y, SKPaint p, float spacing)
    {
        if (spacing == 0) { c.DrawText(s, x, y, p); return; }
        foreach (var ch in s)
        {
            var t = ch.ToString();
            c.DrawText(t, x, y, p);
            x += p.MeasureText(t) + spacing;
        }
    }

    // ------------------------------------------------------------ brush

    static void DrawBrush(SKCanvas c, EditLayer l, int w, int h)
    {
        // own layer so the eraser strokes only remove this layer's paint
        c.SaveLayer();
        foreach (var s in l.Strokes) DrawStroke(c, s, w, h);
        c.Restore();
    }

    public static void DrawStroke(SKCanvas c, BrushStroke s, int w, int h)
    {
        if (s.Points.Count < 2) return;
        var size = Math.Max(0.5f, s.Size * w);
        var col = ParseColor(s.Color, SKColors.Red);
        var opacity = s.Type == BrushType.Highlighter ? Math.Min(s.Opacity, 0.45f) : s.Opacity;
        using var p = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = size,
            StrokeCap = s.Type == BrushType.Square || s.Type == BrushType.Highlighter ? SKStrokeCap.Square : SKStrokeCap.Round,
            StrokeJoin = s.Type == BrushType.Square ? SKStrokeJoin.Miter : SKStrokeJoin.Round,
            Color = s.Eraser ? SKColors.Black : col.WithAlpha((byte)Math.Round(col.Alpha * Math.Clamp(opacity, 0, 1))),
            BlendMode = s.Eraser ? SKBlendMode.DstOut : s.Type == BrushType.Highlighter ? SKBlendMode.Multiply : SKBlendMode.SrcOver,
        };
        if (s.Eraser) p.Color = SKColors.Black.WithAlpha((byte)Math.Round(255 * Math.Clamp(s.Opacity, 0, 1)));
        var soft = (1 - Math.Clamp(s.Hardness, 0, 1)) * size * 0.35f;
        if (soft > 0.3f) p.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, soft);
        if (s.Type == BrushType.Spray && !s.Eraser)
        {
            p.Style = SKPaintStyle.Fill;
            var rnd = new Random(s.Points.Count * 7919 + (int)(s.Points[0] * 10000));
            var dot = Math.Max(0.6f, size / 18);
            for (var i = 0; i + 1 < s.Points.Count; i += 2)
                for (var k = 0; k < 14; k++)
                {
                    var a = rnd.NextDouble() * Math.PI * 2; var r = Math.Sqrt(rnd.NextDouble()) * size / 2;
                    c.DrawCircle(s.Points[i] * w + (float)(Math.Cos(a) * r), s.Points[i + 1] * h + (float)(Math.Sin(a) * r), dot, p);
                }
            return;
        }
        if (s.Points.Count == 2) { p.Style = SKPaintStyle.Fill; c.DrawCircle(s.Points[0] * w, s.Points[1] * h, size / 2, p); return; }
        using var path = new SKPath();
        path.MoveTo(s.Points[0] * w, s.Points[1] * h);
        // smooth with quadratic curves through the midpoints
        for (var i = 2; i + 3 < s.Points.Count; i += 2)
        {
            float x0 = s.Points[i] * w, y0 = s.Points[i + 1] * h, x1 = s.Points[i + 2] * w, y1 = s.Points[i + 3] * h;
            path.QuadTo(x0, y0, (x0 + x1) / 2, (y0 + y1) / 2);
        }
        path.LineTo(s.Points[^2] * w, s.Points[^1] * h);
        c.DrawPath(path, p);
    }

    // ------------------------------------------------------------ line

    static float[]? Dash(LineStyle st, float width) => st switch
    {
        LineStyle.Dashed => new[] { width * 3, width * 2 },
        LineStyle.Dotted => new[] { 0.01f, width * 2 },
        LineStyle.DashDot => new[] { width * 3, width * 1.5f, 0.01f, width * 1.5f },
        _ => null,
    };

    static void DrawLine(SKCanvas c, EditLayer l, int w, int h)
    {
        var width = Math.Max(0.5f, l.StrokeWidth * w);
        var a = new SKPoint(l.X1 * w, l.Y1 * h); var b = new SKPoint(l.X2 * w, l.Y2 * h);
        var col = ParseColor(l.Color, SKColors.Red); // a line has one colour: its Color
        using var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, Color = col, StrokeCap = l.LineStyle == LineStyle.Dotted ? SKStrokeCap.Round : SKStrokeCap.Butt };
        if (Dash(l.LineStyle, width) is { } d) p.PathEffect = SKPathEffect.CreateDash(d, 0);
        // pull the line back under arrow heads so the tip stays sharp
        var dir = b - a; var len = (float)Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
        var u = len > 0 ? new SKPoint(dir.X / len, dir.Y / len) : new SKPoint(1, 0);
        var head = width * 4;
        var a2 = l.StartCap == LineCap.Arrow ? a + new SKPoint(u.X * head * 0.8f, u.Y * head * 0.8f) : a;
        var b2 = l.EndCap == LineCap.Arrow ? b - new SKPoint(u.X * head * 0.8f, u.Y * head * 0.8f) : b;
        c.DrawLine(a2, b2, p);
        Cap(c, l.StartCap, a, new SKPoint(-u.X, -u.Y), width, col);
        Cap(c, l.EndCap, b, u, width, col);
    }

    static void Cap(SKCanvas c, LineCap cap, SKPoint tip, SKPoint u, float width, SKColor col)
    {
        if (cap == LineCap.None) return;
        using var p = new SKPaint { IsAntialias = true, Color = col, Style = SKPaintStyle.Fill };
        switch (cap)
        {
            case LineCap.Arrow:
            {
                var head = width * 4; var n = new SKPoint(-u.Y, u.X);
                using var path = new SKPath();
                path.MoveTo(tip);
                path.LineTo(tip.X - u.X * head + n.X * head * 0.55f, tip.Y - u.Y * head + n.Y * head * 0.55f);
                path.LineTo(tip.X - u.X * head - n.X * head * 0.55f, tip.Y - u.Y * head - n.Y * head * 0.55f);
                path.Close();
                c.DrawPath(path, p);
                break;
            }
            case LineCap.Round: c.DrawCircle(tip, width / 2, p); break;
            case LineCap.Dot: c.DrawCircle(tip, width * 1.4f, p); break;
            case LineCap.Square:
                c.Save(); c.RotateRadians((float)Math.Atan2(u.Y, u.X), tip.X, tip.Y);
                c.DrawRect(tip.X - width / 2, tip.Y - width / 2, width, width, p);
                c.Restore();
                break;
        }
    }

    // ------------------------------------------------------------ shapes

    public static SKPath ShapePath(EditLayer l, SKRect r)
    {
        var path = new SKPath();
        float cx = r.MidX, cy = r.MidY, rw = r.Width / 2, rh = r.Height / 2;
        switch (l.Shape)
        {
            case ShapeKind.Rectangle: path.AddRect(r); break;
            case ShapeKind.RoundedRectangle: { var k = Math.Clamp(l.Corner, 0, 0.5f) * Math.Min(r.Width, r.Height); path.AddRoundRect(r, k, k); break; }
            case ShapeKind.Circle: path.AddCircle(cx, cy, Math.Min(rw, rh)); break;
            case ShapeKind.Ellipse: path.AddOval(r); break;
            case ShapeKind.Triangle: path.MoveTo(cx, r.Top); path.LineTo(r.Right, r.Bottom); path.LineTo(r.Left, r.Bottom); path.Close(); break;
            case ShapeKind.Diamond: path.MoveTo(cx, r.Top); path.LineTo(r.Right, cy); path.LineTo(cx, r.Bottom); path.LineTo(r.Left, cy); path.Close(); break;
            case ShapeKind.Polygon:
            {
                var n = Math.Clamp(l.Sides, 3, 12);
                for (var i = 0; i < n; i++)
                {
                    var a = -Math.PI / 2 + i * 2 * Math.PI / n;
                    var pt = new SKPoint(cx + (float)Math.Cos(a) * rw, cy + (float)Math.Sin(a) * rh);
                    if (i == 0) path.MoveTo(pt); else path.LineTo(pt);
                }
                path.Close();
                break;
            }
            case ShapeKind.Star:
            {
                var n = Math.Clamp(l.Sides, 3, 12);
                for (var i = 0; i < n * 2; i++)
                {
                    var a = -Math.PI / 2 + i * Math.PI / n; var k = i % 2 == 0 ? 1f : 0.45f;
                    var pt = new SKPoint(cx + (float)Math.Cos(a) * rw * k, cy + (float)Math.Sin(a) * rh * k);
                    if (i == 0) path.MoveTo(pt); else path.LineTo(pt);
                }
                path.Close();
                break;
            }
            case ShapeKind.Arrow:
            {
                var shaft = r.Height * 0.32f; var headX = r.Left + r.Width * 0.62f;
                path.MoveTo(r.Left, cy - shaft / 2); path.LineTo(headX, cy - shaft / 2); path.LineTo(headX, r.Top);
                path.LineTo(r.Right, cy); path.LineTo(headX, r.Bottom); path.LineTo(headX, cy + shaft / 2); path.LineTo(r.Left, cy + shaft / 2); path.Close();
                break;
            }
            case ShapeKind.Heart:
            {
                path.MoveTo(cx, r.Bottom);
                path.CubicTo(r.Left - rw * 0.1f, cy + rh * 0.1f, r.Left + rw * 0.05f, r.Top - rh * 0.25f, cx, r.Top + rh * 0.45f);
                path.CubicTo(r.Right - rw * 0.05f, r.Top - rh * 0.25f, r.Right + rw * 0.1f, cy + rh * 0.1f, cx, r.Bottom);
                path.Close();
                break;
            }
            case ShapeKind.SpeechBubble:
            {
                var body = new SKRect(r.Left, r.Top, r.Right, r.Top + r.Height * 0.78f);
                var k = Math.Min(body.Width, body.Height) * 0.2f;
                path.AddRoundRect(body, k, k);
                using var tail = new SKPath();
                tail.MoveTo(r.Left + r.Width * 0.22f, body.Bottom - 1); tail.LineTo(r.Left + r.Width * 0.18f, r.Bottom); tail.LineTo(r.Left + r.Width * 0.42f, body.Bottom - 1); tail.Close();
                using var u = path.Op(tail, SKPathOp.Union);
                if (u != null) { path.Dispose(); return new SKPath(u); }
                break;
            }
        }
        return path;
    }

    static void DrawShape(SKCanvas c, EditLayer l, int w, int h)
    {
        var r = SKRect.Create((l.X - l.W / 2) * w, (l.Y - l.H / 2) * h, l.W * w, l.H * h);
        c.Save();
        if (l.Rotation != 0) c.RotateDegrees(l.Rotation, r.MidX, r.MidY);
        using var path = ShapePath(l, r);
        if (l.Filled && l.FillOpacity > 0)
        {
            var col = ParseColor(l.Color, SKColors.SteelBlue);
            using var f = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = col.WithAlpha((byte)Math.Round(col.Alpha * Math.Clamp(l.FillOpacity, 0, 1))) };
            c.DrawPath(path, f);
        }
        if (l.StrokeWidth > 0 && l.StrokeOpacity > 0)
        {
            var col = ParseColor(l.StrokeColor, SKColors.Black);
            using var s = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = l.StrokeWidth * w, StrokeJoin = SKStrokeJoin.Round, Color = col.WithAlpha((byte)Math.Round(col.Alpha * Math.Clamp(l.StrokeOpacity, 0, 1))) };
            if (Dash(l.LineStyle, l.StrokeWidth * w) is { } d) s.PathEffect = SKPathEffect.CreateDash(d, 0);
            c.DrawPath(path, s);
        }
        c.Restore();
    }

    // ------------------------------------------------------------ magic eraser patch

    // decoded pictures by asset id (ids are content hashes, so an entry never goes stale); kept small
    static readonly Dictionary<string, SKBitmap> s_decoded = new();
    static readonly LinkedList<string> s_decodedOrder = new();
    static long s_decodedPixels;
    const long MaxDecodedPixels = 120_000_000;

    /// <summary>The decoded picture for an asset (shared, don't dispose), decoding it once.</summary>
    public static SKBitmap? Decoded(LayerDoc doc, string id)
    {
        lock (s_decoded)
        {
            if (s_decoded.TryGetValue(id, out var hit)) { s_decodedOrder.Remove(id); s_decodedOrder.AddLast(id); return hit; }
        }
        if (!doc.Assets.TryGetValue(id, out var png)) return null;
        var bmp = SKBitmap.Decode(png);
        if (bmp == null) return null;
        lock (s_decoded)
        {
            if (s_decoded.TryGetValue(id, out var other)) { bmp.Dispose(); return other; }
            s_decoded[id] = bmp; s_decodedOrder.AddLast(id); s_decodedPixels += (long)bmp.Width * bmp.Height;
            // drop the least recently used, but never the one just added (it may be drawn right now on another thread)
            while (s_decodedPixels > MaxDecodedPixels && s_decodedOrder.First!.Value != id)
            {
                var old = s_decodedOrder.First.Value; s_decodedOrder.RemoveFirst();
                if (s_decoded.Remove(old, out var ob)) { s_decodedPixels -= (long)ob.Width * ob.Height; }
                // not disposed: a render on another thread may still hold it; the GC frees it
            }
        }
        return bmp;
    }

    static void DrawPatch(SKCanvas c, EditLayer l, LayerDoc doc, int w, int h)
    {
        var bmp = Decoded(doc, l.PatchAsset);
        if (bmp == null) return;
        var r = SKRect.Create((l.X - l.W / 2) * w, (l.Y - l.H / 2) * h, l.W * w, l.H * h);
        using var p = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        c.Save();
        if (l.Rotation != 0) c.RotateDegrees(l.Rotation, r.MidX, r.MidY);
        c.DrawBitmap(bmp, r, p);
        c.Restore();
    }

    // ------------------------------------------------------------ background

    /// <summary>The subject mask scaled to w×h as an alpha-only bitmap (null when missing).</summary>
    public static SKBitmap? Mask(LayerDoc doc, EditLayer l, int w, int h)
    {
        if (!doc.Assets.TryGetValue(l.MaskAsset, out var png)) return null;
        using var src = SKBitmap.Decode(png);
        if (src == null) return null;
        var m = SelectionMask.FromBitmap(src);
        if (l.Feather > 0) m = m.Feathered(l.Feather / 100f);
        return m.Resized(w, h).ToAlphaBitmap();
    }

    static SKBitmap? ApplyBackground(SKBitmap cur, EditLayer l, LayerDoc doc)
    {
        int w = cur.Width, h = cur.Height;
        if (!doc.Assets.TryGetValue(l.MaskAsset, out var png)) return null;
        var m = SelectionMask.FromPng(png);
        if (l.Feather > 0) m = m.Feathered(l.Feather / 100f);
        m = m.Resized(w, h);
        var px = PixelBuf.Rgba(cur);
        // what goes behind the subject
        byte[] bg;
        switch (l.Mode)
        {
            case BackgroundMode.Blur:
            {
                // blur the background only: the subject is cut out first and its hole filled from around it, so the
                // subject's colours don't bleed into a halo
                var cut = (byte[])px.Clone();
                for (var i = 0; i < m.A.Length; i++) cut[i * 4 + 3] = (byte)(cut[i * 4 + 3] * (255 - m.A[i]) / 255);
                using var cutBmp = PixelBuf.FromRgba(cut, w, h);
                var sigma = Math.Max(0.5f, l.Blur * Math.Max(w, h));
                using var blurred = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
                using (var bc = new SKCanvas(blurred))
                {
                    bc.Clear(SKColors.Transparent);
                    using var bp = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp) };
                    bc.DrawBitmap(cutBmp, 0, 0, bp);
                }
                bg = PixelBuf.Rgba(blurred);
                for (var i = 0; i < bg.Length; i += 4)
                {
                    // straight colour is already the average of the covered neighbours; where nothing was covered
                    // (deep inside a big subject) fall back to the picture
                    if (bg[i + 3] < 6) { bg[i] = px[i]; bg[i + 1] = px[i + 1]; bg[i + 2] = px[i + 2]; }
                    bg[i + 3] = px[i + 3];
                }
                break;
            }
            case BackgroundMode.Color:
            {
                var c = ParseColor(l.Color, SKColors.White);
                bg = new byte[px.Length];
                for (var i = 0; i < bg.Length; i += 4) { bg[i] = c.Red; bg[i + 1] = c.Green; bg[i + 2] = c.Blue; bg[i + 3] = c.Alpha; }
                break;
            }
            default:
                bg = new byte[px.Length]; // Remove: transparent
                break;
        }
        // subject over background, by the mask (premultiplied "over" so soft edges blend naturally)
        var o = new byte[px.Length];
        var op = Math.Clamp(l.Opacity, 0, 1);
        for (var i = 0; i < m.A.Length; i++)
        {
            var k = i * 4;
            var sa = px[k + 3] / 255f * (m.A[i] / 255f);
            var ba = bg[k + 3] / 255f * (1 - sa);
            var a = sa + ba;
            if (a > 0)
            {
                for (var ch = 0; ch < 3; ch++) o[k + ch] = (byte)Math.Round((px[k + ch] * sa + bg[k + ch] * ba) / a);
                o[k + 3] = (byte)Math.Round(a * 255);
            }
            if (op < 1)
            {
                // layer opacity: mix the edited picture with the picture below
                float oa = o[k + 3] / 255f, pa = px[k + 3] / 255f, na = oa * op + pa * (1 - op);
                if (na <= 0) { o[k + 3] = 0; continue; }
                for (var ch = 0; ch < 3; ch++) o[k + ch] = (byte)Math.Round((o[k + ch] * oa * op + px[k + ch] * pa * (1 - op)) / na);
                o[k + 3] = (byte)Math.Round(na * 255);
            }
        }
        return PixelBuf.FromRgba(o, w, h);
    }
}
