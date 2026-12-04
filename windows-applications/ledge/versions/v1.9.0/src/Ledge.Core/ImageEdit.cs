using SkiaSharp;

namespace Ledge.Core;

public enum ImageFilter { None, Grayscale, Sepia, Invert, Vivid, Cool, Warm }

/// <summary>
/// Everything the editing canvas does, as one immutable state. Applying it is deterministic, so the preview (on a
/// smaller copy) and the saved file (full size) match, and undo is just a stack of states.
/// Order: 90° turns and flips → straighten and skew (free transform) → crop → resize → colour.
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
    /// <summary>Crop rectangle as fractions (0…1) of the transformed picture; null = whole picture.</summary>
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

    public bool IsIdentity => this == new ImageEditState();
    public bool HasGeometry => Turns % 4 != 0 || FlipH || FlipV || Angle != 0 || SkewX != 0 || SkewY != 0 || StretchX != 1 || StretchY != 1;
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

    /// <summary>Size of the picture after the geometric step (before crop).</summary>
    public static SKSizeI TransformedSize(ImageEditState s, int w, int h)
    {
        if (!s.HasGeometry) return new SKSizeI(w, h);
        var r = GeometryMatrix(s, w, h).MapRect(SKRect.Create(0, 0, w, h));
        return new SKSizeI(Math.Max(1, (int)Math.Ceiling(r.Width - 0.01f)), Math.Max(1, (int)Math.Ceiling(r.Height - 0.01f)));
    }

    public static SKBitmap Geometry(SKBitmap src, ImageEditState s)
    {
        if (!s.HasGeometry) return src.Copy();
        var size = TransformedSize(s, src.Width, src.Height);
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
