using Ledge.Core;
using SkiaSharp;

namespace Ledge.Tests;

public class CropMathTests
{
    static readonly SKRect Box = SKRect.Create(0.2f, 0.2f, 0.4f, 0.4f);
    static void Near(float a, float b) => Assert.True(Math.Abs(a - b) < 1e-4, $"{a} vs {b}");

    [Fact]
    public void Corner_Free_MovesOnlyThatCorner()
    {
        var r = CropMath.Drag(Box, "br", 0.1f, 0.05f, null, false);
        Near(r.Left, 0.2f); Near(r.Top, 0.2f); Near(r.Right, 0.7f); Near(r.Bottom, 0.65f);
        var t = CropMath.Drag(Box, "tl", -0.1f, 0.1f, null, false);
        Near(t.Left, 0.1f); Near(t.Top, 0.3f); Near(t.Right, 0.6f); Near(t.Bottom, 0.6f);
    }

    [Theory]
    [InlineData("r", 0.1f, 0f, 0.2f, 0.2f, 0.7f, 0.6f)]
    [InlineData("l", -0.1f, 0f, 0.1f, 0.2f, 0.6f, 0.6f)]
    [InlineData("t", 0f, -0.15f, 0.2f, 0.05f, 0.6f, 0.6f)]
    [InlineData("b", 0.3f, 0.1f, 0.2f, 0.2f, 0.6f, 0.7f)]
    public void Edge_Free_MovesOnlyThatEdge(string h, float dx, float dy, float l, float t, float r, float b)
    {
        var x = CropMath.Drag(Box, h, dx, dy, null, false);
        Near(x.Left, l); Near(x.Top, t); Near(x.Right, r); Near(x.Bottom, b);
    }

    [Fact]
    public void Ratio_Corner_KeepsRatio_AnchoredAtOppositeCorner()
    {
        var r = CropMath.Drag(Box, "br", 0.2f, 0f, 1f, false);
        Near(r.Width, r.Height); Near(r.Left, 0.2f); Near(r.Top, 0.2f); Near(r.Width, 0.6f);
        var r2 = CropMath.Drag(Box, "tl", 0f, -0.1f, 2f, false); // wide ratio
        Near(r2.Width / r2.Height, 2f); Near(r2.Right, 0.6f); Near(r2.Bottom, 0.6f);
    }

    [Fact]
    public void Ratio_Edge_OtherSideFollows_Centered()
    {
        var r = CropMath.Drag(Box, "r", 0.1f, 0f, 1f, false);
        Near(r.Width, 0.5f); Near(r.Height, 0.5f); Near(r.Left, 0.2f); Near(r.MidY, Box.MidY);
    }

    [Fact]
    public void FromCenter_GrowsBothSides()
    {
        var r = CropMath.Drag(Box, "r", 0.05f, 0f, null, true);
        Near(r.Width, 0.5f); Near(r.MidX, Box.MidX); Near(r.Top, Box.Top); Near(r.Height, Box.Height);
        var c = CropMath.Drag(Box, "br", 0.05f, 0.05f, 1f, true);
        Near(c.MidX, Box.MidX); Near(c.MidY, Box.MidY); Near(c.Width, c.Height); Near(c.Width, 0.5f);
    }

    [Fact]
    public void StaysInsidePicture_AndKeepsRatio()
    {
        var r = CropMath.Drag(Box, "br", 5f, 0f, 1f, false);
        Assert.True(r.Right <= 1.0001f && r.Bottom <= 1.0001f);
        Near(r.Width, r.Height); Near(r.Width, 0.8f);
        var c = CropMath.Drag(Box, "br", 5f, 5f, null, true);
        Assert.True(c.Left >= -0.0001f && c.Top >= -0.0001f && c.Right <= 1.0001f && c.Bottom <= 1.0001f);
    }

    [Fact]
    public void MinimumSize()
    {
        var r = CropMath.Drag(Box, "br", -1f, -1f, null, false);
        Near(r.Width, 0.02f); Near(r.Height, 0.02f);
    }

    [Fact]
    public void HitTest_CornersEdgesMove()
    {
        var r = SKRect.Create(100, 100, 200, 100);
        Assert.Equal("tl", CropMath.HitTest(r, 103, 98));
        Assert.Equal("br", CropMath.HitTest(r, 300, 200));
        Assert.Equal("t", CropMath.HitTest(r, 200, 101));
        Assert.Equal("r", CropMath.HitTest(r, 298, 150));
        Assert.Equal("l", CropMath.HitTest(r, 100, 150));
        Assert.Equal("b", CropMath.HitTest(r, 150, 205));
        Assert.Equal("move", CropMath.HitTest(r, 200, 150));
        Assert.Null(CropMath.HitTest(r, 10, 10));
    }

    [Fact]
    public void Presets_IncludeEveryRequestedRatio()
    {
        Assert.Equal(new[] { "Free", "Original", "1:1", "4:3", "3:4", "16:9", "9:16", "3:2", "2:3", "Custom" }, CropMath.Presets.Select(p => p.Name));
    }
}

public class PerspectiveTests
{
    [Fact]
    public void Homography_MapsCorners()
    {
        var from = new[] { new SKPoint(10, 20), new SKPoint(200, 5), new SKPoint(220, 180), new SKPoint(0, 150) };
        var to = new[] { new SKPoint(0, 0), new SKPoint(100, 0), new SKPoint(100, 80), new SKPoint(0, 80) };
        var m = ImageEdit.Homography(from, to);
        for (var i = 0; i < 4; i++)
        {
            var p = m.MapPoint(from[i]);
            Assert.True(SKPoint.Distance(p, to[i]) < 0.01, $"{i}: {p}");
        }
    }

    [Fact]
    public void Quad_SizeAndConvexity()
    {
        var q = new PerspQuad(new SKPoint(0.1f, 0.1f), new SKPoint(0.9f, 0.2f), new SKPoint(0.8f, 0.9f), new SKPoint(0.2f, 0.8f));
        Assert.True(q.IsConvex);
        var s = q.OutputSize(1000, 500);
        Assert.InRange(s.Width, 700, 830);
        Assert.InRange(s.Height, 355, 370);
        var crossed = q with { TR = new SKPoint(0.2f, 0.8f), BL = new SKPoint(0.9f, 0.2f) };
        Assert.False(crossed.IsConvex); // mirrored
        Assert.False((q with { TR = q.BR, BR = q.TR }).IsConvex); // bow-tie
        Assert.True(PerspQuad.Full.IsFull);
    }

    [Fact]
    public void Perspective_StraightensATrapezoid()
    {
        using var src = new SKBitmap(400, 300);
        using (var c = new SKCanvas(src))
        {
            c.Clear(SKColors.Black);
            using var path = new SKPath();
            path.MoveTo(120, 40); path.LineTo(280, 40); path.LineTo(380, 260); path.LineTo(20, 260); path.Close();
            c.DrawPath(path, new SKPaint { Color = SKColors.White, IsAntialias = false });
        }
        var q = new PerspQuad(new SKPoint(120 / 400f, 40 / 300f), new SKPoint(280 / 400f, 40 / 300f), new SKPoint(380 / 400f, 260 / 300f), new SKPoint(20 / 400f, 260 / 300f));
        using var outBmp = ImageEdit.Perspective(src, q);
        Assert.Equal(q.OutputSize(400, 300), new SKSizeI(outBmp.Width, outBmp.Height));
        // away from the very edges the result is all white (the trapezoid filled the whole output)
        var white = 0; var total = 0;
        for (var y = 4; y < outBmp.Height - 4; y += 3)
        for (var x = 4; x < outBmp.Width - 4; x += 3) { total++; if (outBmp.GetPixel(x, y).Red > 200) white++; }
        Assert.True(white > total * 0.97, $"{white}/{total}");
    }

    [Fact]
    public void Apply_WithPerspectiveAndCrop_MatchesOutputSize()
    {
        using var src = new SKBitmap(300, 200);
        src.Erase(SKColors.CadetBlue);
        var q = new PerspQuad(new SKPoint(0.1f, 0.1f), new SKPoint(0.9f, 0.05f), new SKPoint(0.95f, 0.9f), new SKPoint(0.05f, 0.95f));
        var s = new ImageEditState { Perspective = q, Crop = SKRect.Create(0.1f, 0.1f, 0.5f, 0.5f), Turns = 1 };
        using var r = ImageEdit.Apply(src, s);
        var expect = ImageEdit.OutputSize(s, 300, 200);
        Assert.Equal(expect, new SKSizeI(r.Width, r.Height));
        Assert.NotEqual(s, s with { Perspective = PerspQuad.Full });
        Assert.Equal(s, s with { Perspective = q });
    }
}
