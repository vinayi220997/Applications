using Ledge.Core;
using SkiaSharp;

namespace Ledge.Tests;

public class LayersTests
{
    static SKBitmap Solid(int w, int h, SKColor c)
    {
        var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var cv = new SKCanvas(b); cv.Clear(c);
        return b;
    }

    static SKColor At(SKBitmap b, int x, int y)
    {
        var px = PixelBuf.Rgba(b); var i = (y * b.Width + x) * 4;
        return new SKColor(px[i], px[i + 1], px[i + 2], px[i + 3]);
    }

    [Fact]
    public void Doc_Add_PictureEditsStayBelowElements()
    {
        var d = new LayerDoc();
        var t = d.Add(new EditLayer { Kind = LayerKind.Text, Name = "T" });
        var bg = d.Add(new EditLayer { Kind = LayerKind.Background, Name = "BG" });
        var me = d.Add(new EditLayer { Kind = LayerKind.MagicEraser, Name = "ME" });
        Assert.Equal(new[] { "BG", "ME", "T" }, d.Layers.Select(l => l.Name));
        Assert.True(d.Move(t.Id, -2));
        Assert.Equal("T", d.Layers[0].Name);
        Assert.False(d.Move(t.Id, -1));
        Assert.True(d.Remove(bg.Id));
        Assert.Null(d.Find(bg.Id));
        Assert.NotNull(d.Find(me.Id));
    }

    [Fact]
    public void Doc_Duplicate_IsIndependentAndOffset()
    {
        var d = new LayerDoc();
        var b = d.Add(new EditLayer { Kind = LayerKind.Brush, Name = "Brush 1", Locked = true });
        b.Strokes.Add(new BrushStroke { Points = { 0.1f, 0.1f, 0.2f, 0.2f } });
        var c = d.Duplicate(b.Id)!;
        Assert.Equal("Brush 1 copy", c.Name);
        Assert.False(c.Locked);
        Assert.NotEqual(b.Id, c.Id);
        Assert.Equal(0.12f, c.Strokes[0].Points[0], 3);
        Assert.Equal(0.1f, b.Strokes[0].Points[0], 3);
        Assert.Equal(1, d.Layers.IndexOf(c));
        Assert.Equal("Brush 2", d.UniqueName("Brush"));
    }

    [Fact]
    public void Doc_Json_RoundTripsLayersAndKeepsAssetsOutOfJson()
    {
        var d = new LayerDoc();
        var id = d.AddAsset(new byte[] { 1, 2, 3 });
        d.Add(new EditLayer { Kind = LayerKind.Shape, Shape = ShapeKind.Star, Rotation = 30, Color = "#FF00FF00" });
        d.Add(new EditLayer { Kind = LayerKind.Background, MaskAsset = id, Mode = BackgroundMode.Blur });
        var json = d.ToJson();
        Assert.DoesNotContain("AQID", json); // base64 of the asset must not be inlined
        var back = LayerDoc.FromJson(json, d.Assets);
        Assert.Equal(2, back.Layers.Count);
        Assert.Equal(ShapeKind.Star, back.Layers[1].Shape);
        Assert.Equal(30, back.Layers[1].Rotation);
        Assert.Equal(BackgroundMode.Blur, back.Layers[0].Mode);
        Assert.Same(d.Assets, back.Assets);
    }

    [Fact]
    public void Render_ShapeLayer_DrawsWithOpacityAndLeavesPictureUntouched()
    {
        using var pic = Solid(200, 100, SKColors.White);
        var d = new LayerDoc();
        d.Add(new EditLayer { Kind = LayerKind.Shape, Shape = ShapeKind.Rectangle, X = 0.5f, Y = 0.5f, W = 0.5f, H = 0.5f, Color = "#FFFF0000", Opacity = 0.5f });
        using var r = LayerRenderer.Render(pic, d);
        var c = At(r, 100, 50);
        Assert.InRange(c.Red, 250, 255); Assert.InRange(c.Green, 120, 135);
        Assert.Equal(SKColors.White, At(r, 5, 5));
        Assert.Equal(SKColors.White, At(pic, 100, 50)); // the original is never painted on
        d.Layers[0].Visible = false;
        using var hidden = LayerRenderer.Render(pic, d);
        Assert.Equal(SKColors.White, At(hidden, 100, 50));
    }

    [Theory]
    [InlineData(ShapeKind.Rectangle)] [InlineData(ShapeKind.RoundedRectangle)] [InlineData(ShapeKind.Circle)]
    [InlineData(ShapeKind.Ellipse)] [InlineData(ShapeKind.Triangle)] [InlineData(ShapeKind.Polygon)]
    [InlineData(ShapeKind.Star)] [InlineData(ShapeKind.Arrow)] [InlineData(ShapeKind.Diamond)]
    [InlineData(ShapeKind.Heart)] [InlineData(ShapeKind.SpeechBubble)]
    public void Render_EveryShapeFillsItsCentre(ShapeKind k)
    {
        using var pic = Solid(200, 200, SKColors.Black);
        var d = new LayerDoc();
        d.Add(new EditLayer { Kind = LayerKind.Shape, Shape = k, X = 0.5f, Y = 0.5f, W = 0.6f, H = 0.6f, Color = "#FF00FF00" });
        using var r = LayerRenderer.Render(pic, d);
        Assert.True(At(r, 100, 100).Green > 200, k.ToString());
        Assert.True(At(r, 3, 3).Green < 10, k.ToString());
    }

    [Fact]
    public void Render_TextAndLineAndBrush_PaintPixels()
    {
        using var pic = Solid(300, 150, SKColors.Black);
        var d = new LayerDoc();
        d.Add(new EditLayer { Kind = LayerKind.Text, Text = "HELLO", FontSize = 0.2f, Color = "#FFFFFFFF", X = 0.5f, Y = 0.5f });
        d.Add(new EditLayer { Kind = LayerKind.Line, X1 = 0.05f, Y1 = 0.9f, X2 = 0.95f, Y2 = 0.9f, StrokeWidth = 0.02f, Color = "#FFFF0000" });
        var brush = d.Add(new EditLayer { Kind = LayerKind.Brush });
        brush.Strokes.Add(new BrushStroke { Points = { 0.05f, 0.1f, 0.3f, 0.1f }, Size = 0.04f, Color = "#FF0000FF", Hardness = 1 });
        using var r = LayerRenderer.Render(pic, d);
        var px = PixelBuf.Rgba(r);
        int white = 0;
        for (var y = 50; y < 100; y++) for (var x = 60; x < 240; x++) if (px[(y * 300 + x) * 4] > 200 && px[(y * 300 + x) * 4 + 2] > 200) white++;
        Assert.True(white > 300, $"text pixels {white}");
        Assert.True(At(r, 150, 135).Red > 200);
        Assert.True(At(r, 50, 15).Blue > 200);
    }

    [Fact]
    public void Render_BrushEraser_RemovesOnlyItsOwnLayersPaint()
    {
        using var pic = Solid(100, 100, SKColors.Black);
        var d = new LayerDoc();
        var b = d.Add(new EditLayer { Kind = LayerKind.Brush });
        b.Strokes.Add(new BrushStroke { Points = { 0.1f, 0.5f, 0.9f, 0.5f }, Size = 0.2f, Color = "#FFFFFFFF", Hardness = 1 });
        b.Strokes.Add(new BrushStroke { Points = { 0.5f, 0.1f, 0.5f, 0.9f }, Size = 0.2f, Eraser = true, Hardness = 1 });
        using var r = LayerRenderer.Render(pic, d);
        Assert.True(At(r, 20, 50).Red > 200);      // painted
        Assert.True(At(r, 50, 50).Red < 30);       // erased back to the picture, not to transparent
        Assert.Equal(255, At(r, 50, 50).Alpha);
    }

    [Fact]
    public void Geometry_TranslateScaleAndHit_FollowRotation()
    {
        var l = new EditLayer { Kind = LayerKind.Shape, X = 0.5f, Y = 0.5f, W = 0.4f, H = 0.1f, Rotation = 90 };
        // rotated 90°, the box is tall: a point above the centre is inside, one to the side is not
        Assert.True(LayerGeometry.Hit(l, 100, 100, 50, 32, 0));
        Assert.False(LayerGeometry.Hit(l, 100, 100, 32, 50, 0));
        LayerGeometry.Translate(l, 0.1f, 0);
        Assert.Equal(0.6f, l.X, 3);
        var line = new EditLayer { Kind = LayerKind.Line, X1 = 0.1f, Y1 = 0.1f, X2 = 0.3f, Y2 = 0.1f };
        LayerGeometry.Translate(line, 0.1f, 0.2f);
        Assert.Equal(0.2f, line.X1, 3); Assert.Equal(0.3f, line.Y2, 3);
    }

    [Fact]
    public void Mask_BrushAddSubtractInvertAndPng()
    {
        var m = new SelectionMask(100, 50);
        m.Brush(new[] { new SKPoint(0.2f, 0.5f), new SKPoint(0.8f, 0.5f) }, 0.1f, 1, add: true);
        Assert.Equal(255, m[50, 25]);
        Assert.Equal(0, m[50, 2]);
        m.Brush(new[] { new SKPoint(0.5f, 0.5f) }, 0.05f, 1, add: false);
        Assert.Equal(0, m[50, 25]);
        Assert.Equal(255, m[25, 25]);
        var inv = m.Inverted();
        Assert.Equal(255, inv[50, 2]);
        var back = SelectionMask.FromPng(m.ToPng());
        Assert.Equal(m.A, back.A);
        var b = m.Bounds()!.Value;
        Assert.InRange(b.Left, 5, 15); Assert.InRange(b.Right, 85, 95);
        var soft = m.Feathered(0.05f);
        Assert.InRange((int)soft[25, 18], 20, 240); // the edge became soft
    }

    [Fact]
    public void Mask_SoftBrushHasFalloff()
    {
        var m = new SelectionMask(200, 200);
        m.Brush(new[] { new SKPoint(0.5f, 0.5f) }, 0.1f, 0, add: true);
        Assert.True(m[100, 100] >= 250);
        Assert.InRange((int)m[100, 110], 60, 240);
        Assert.Equal(0, m[100, 125]);
    }

    /// <summary>A coloured disc on a textured gradient background.</summary>
    static SKBitmap SubjectScene(int w = 400, int h = 300)
    {
        var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var c = new SKCanvas(b);
        using (var g = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(w, h), new[] { new SKColor(70, 130, 180), new SKColor(150, 190, 220) }, SKShaderTileMode.Clamp) })
            c.DrawRect(0, 0, w, h, g);
        var rnd = new Random(3);
        using var dot = new SKPaint { Color = new SKColor(255, 255, 255, 40) };
        for (var i = 0; i < 300; i++) c.DrawCircle(rnd.Next(w), rnd.Next(h), 2, dot);
        using var subj = new SKPaint { Color = new SKColor(200, 60, 40), IsAntialias = true };
        c.DrawCircle(w / 2f, h / 2f, h * 0.28f, subj);
        return b;
    }

    [Fact]
    public void AutoSubject_FindsTheDisc()
    {
        using var scene = SubjectScene();
        var m = SelectionMask.AutoSubject(scene, 200, 400);
        Assert.Equal(400, m.Width);
        // intersection over union with the true disc
        double inter = 0, uni = 0;
        for (var y = 0; y < 300; y++)
            for (var x = 0; x < 400; x++)
            {
                var truth = (x - 200) * (x - 200) + (y - 150) * (y - 150) <= 84 * 84;
                var sel = m[x, y] > 127;
                if (truth && sel) inter++;
                if (truth || sel) uni++;
            }
        Assert.True(inter / uni > 0.9, $"IoU {inter / uni:0.000}");
    }

    [Fact]
    public void Background_Remove_MakesBackgroundTransparentAndKeepsSubject()
    {
        using var scene = SubjectScene();
        var d = new LayerDoc();
        var m = SelectionMask.AutoSubject(scene, 200, 400);
        d.Add(new EditLayer { Kind = LayerKind.Background, Mode = BackgroundMode.Remove, MaskAsset = d.AddAsset(m.ToPng()), Feather = 0 });
        using var r = LayerRenderer.Render(scene, d);
        Assert.Equal(0, At(r, 10, 10).Alpha);
        var c = At(r, 200, 150);
        Assert.Equal(255, c.Alpha); Assert.True(c.Red > 180);
        // colour mode puts a solid colour behind it, blur keeps it opaque
        d.Layers[0].Mode = BackgroundMode.Color; d.Layers[0].Color = "#FF00FF00";
        using var col = LayerRenderer.Render(scene, d);
        Assert.True(At(col, 10, 10).Green > 240);
        d.Layers[0].Mode = BackgroundMode.Blur; d.Layers[0].Blur = 0.03f;
        using var bl = LayerRenderer.Render(scene, d);
        Assert.Equal(255, At(bl, 10, 10).Alpha);
        Assert.True(At(bl, 200, 150).Red > 180);
        // a blurred background near the subject must not glow red from the subject
        var near = At(bl, 200 + 95, 150);
        Assert.True(near.Red < 160, $"halo {near}");
    }

    static double MeanError(SKBitmap a, SKBitmap b, SKRectI r)
    {
        var pa = PixelBuf.Rgba(a); var pb = PixelBuf.Rgba(b); double s = 0; var n = 0;
        for (var y = r.Top; y < r.Bottom; y++)
            for (var x = r.Left; x < r.Right; x++)
            {
                var i = (y * a.Width + x) * 4;
                for (var ch = 0; ch < 3; ch++) s += Math.Abs(pa[i + ch] - pb[i + ch]);
                n += 3;
            }
        return s / n;
    }

    [Fact]
    public void Inpaint_RebuildsStripesUnderAnObject()
    {
        // vertical stripes with a red block on top: erasing the block should bring the stripes back, not a flat colour
        const int w = 240, h = 160;
        using var clean = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(clean))
        {
            c.Clear(new SKColor(240, 230, 200));
            using var p = new SKPaint { Color = new SKColor(40, 80, 160) };
            for (var x = 0; x < w; x += 16) c.DrawRect(x, 0, 8, h, p);
        }
        using var withObj = clean.Copy();
        using (var c = new SKCanvas(withObj)) { using var p = new SKPaint { Color = SKColors.Red }; c.DrawRect(100, 60, 40, 40, p); }
        var mask = new SelectionMask(w, h);
        for (var y = 58; y < 102; y++) for (var x = 98; x < 142; x++) mask.A[y * w + x] = 255;

        var reports = new List<double>();
        using var res = Inpaint.Fill(withObj, mask, seed: 1, progress: new SyncProgress(reports))!;
        Assert.NotNull(res);
        Assert.True(res.Rect.Contains(new SKRectI(98, 58, 142, 102)));
        // compose like the layer does
        using var outBmp = withObj.Copy();
        using (var c = new SKCanvas(outBmp)) c.DrawBitmap(res.Patch, res.Rect.Left, res.Rect.Top);
        var inner = new SKRectI(100, 60, 140, 100);
        var err = MeanError(outBmp, clean, inner);
        var flatErr = MeanError(Flat(clean, new SKColor(140, 155, 180)), clean, inner);
        Assert.True(err < flatErr * 0.5, $"error {err:0.0} vs flat {flatErr:0.0}");
        // no red left
        var px = PixelBuf.Rgba(outBmp);
        for (var y = 60; y < 100; y++) for (var x = 100; x < 140; x++) { var i = (y * w + x) * 4; Assert.False(px[i] > 200 && px[i + 1] < 60, $"red at {x},{y}"); }
        // outside the hole stays untouched
        Assert.Equal(At(clean, 10, 10), At(outBmp, 10, 10));
        Assert.True(reports.Count > 2 && reports[^1] == 1);
    }

    [Fact]
    public void Inpaint_SeedChangesResultAndEmptyMaskReturnsNull()
    {
        using var pic = SubjectScene(160, 120);
        Assert.Null(Inpaint.Fill(pic, new SelectionMask(160, 120)));
        var m = new SelectionMask(160, 120);
        m.Brush(new[] { new SKPoint(0.5f, 0.5f) }, 0.12f, 1, true);
        using var a = Inpaint.Fill(pic, m, seed: 1)!;
        using var b = Inpaint.Fill(pic, m, seed: 2)!;
        Assert.NotEqual(PixelBuf.Rgba(a.Patch), PixelBuf.Rgba(b.Patch));
    }

    [Fact]
    public void Inpaint_CanBeCancelled()
    {
        using var pic = SubjectScene(400, 300);
        var m = new SelectionMask(400, 300);
        m.Brush(new[] { new SKPoint(0.5f, 0.5f) }, 0.2f, 1, true);
        using var cts = new CancellationTokenSource(); cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Inpaint.Fill(pic, m, ct: cts.Token));
    }

    [Fact]
    public void Inpaint_LargePictureStaysFast()
    {
        using var pic = SubjectScene(3000, 2000);
        var m = new SelectionMask(3000, 2000);
        m.Brush(new[] { new SKPoint(0.45f, 0.5f), new SKPoint(0.55f, 0.5f) }, 0.08f, 1, true);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using var r = Inpaint.Fill(pic, m)!;
        Assert.True(sw.Elapsed.TotalSeconds < 30, $"{sw.Elapsed.TotalSeconds:0.0}s");
        Assert.True(r.Rect.Width > 300); // full resolution patch, not a thumbnail
        Assert.Equal(r.Rect.Width, r.Patch.Width);
    }

    static SKBitmap Flat(SKBitmap like, SKColor c) => Solid(like.Width, like.Height, c);

    sealed class SyncProgress(List<double> list) : IProgress<double> { public void Report(double v) { lock (list) list.Add(v); } }
}
