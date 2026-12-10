using Ledge.Core;
using SkiaSharp;

namespace Ledge.Tests;

public class AreaSelectionTests
{
    static readonly PxBox Screen = new(0, 0, 400, 300);

    [Fact]
    public void Rectangle_selects_exactly_its_pixels()
    {
        var sel = AreaSelection.Of(SelShape.Rect(10, 10, 30, 20));
        Assert.Equal(new PxBox(10, 10, 20, 10), sel.Extent(Screen));
        Assert.Equal(200, sel.SelectedPixels(Screen));
    }

    [Fact]
    public void Subtracting_cuts_a_hole_and_order_matters()
    {
        var sel = AreaSelection.Of(SelShape.Rect(0, 0, 100, 100), SelShape.Rect(25, 25, 75, 75, SelOp.Subtract));
        Assert.Equal(10000 - 2500, sel.SelectedPixels(Screen));
        // adding back inside the hole
        sel.Shapes.Add(SelShape.Rect(40, 40, 60, 60));
        Assert.Equal(10000 - 2500 + 400, sel.SelectedPixels(Screen));
        // a subtraction alone selects nothing
        Assert.True(AreaSelection.Of(SelShape.Rect(0, 0, 10, 10, SelOp.Subtract)).IsEmpty);
    }

    [Fact]
    public void Ellipse_area_is_close_to_pi_r_squared()
    {
        var sel = AreaSelection.Of(SelShape.Ellipse(0, 0, 200, 100));
        var n = sel.SelectedPixels(Screen);
        Assert.InRange(n, Math.PI * 100 * 50 * 0.98, Math.PI * 100 * 50 * 1.02);
        Assert.True(sel.Shapes[0].Contains(100, 50));
        Assert.False(sel.Shapes[0].Contains(2, 2));
    }

    [Fact]
    public void Polygon_by_points_selects_a_tilted_band()
    {
        // a 45° band, like text running diagonally
        var band = SelShape.Poly(new[] { new SelPoint(50, 150), new SelPoint(150, 50), new SelPoint(170, 70), new SelPoint(70, 170) });
        var sel = AreaSelection.Of(band);
        var n = sel.SelectedPixels(Screen);
        var expected = Math.Sqrt(2) * 100 * Math.Sqrt(2) * 20;   // length × width
        Assert.InRange(n, expected * 0.95, expected * 1.05);
        Assert.True(band.Contains(110, 110));
        Assert.False(band.Contains(60, 60));
    }

    [Fact]
    public void Free_hand_lasso_with_many_points_works()
    {
        var pts = Enumerable.Range(0, 360).Select(d => new SelPoint(200 + 80 * Math.Cos(d * Math.PI / 180), 150 + 80 * Math.Sin(d * Math.PI / 180)));
        var sel = AreaSelection.Of(SelShape.Poly(pts, lasso: true));
        Assert.InRange(sel.SelectedPixels(Screen), Math.PI * 6400 * 0.98, Math.PI * 6400 * 1.02);
        Assert.Equal(SelShapeKind.Lasso, sel.Shapes[0].Kind);
    }

    [Fact]
    public void Separate_areas_are_found_in_reading_order()
    {
        var sel = AreaSelection.Of(
            SelShape.Rect(200, 10, 260, 40),
            SelShape.Rect(10, 12, 60, 40),
            SelShape.Rect(10, 100, 100, 150),
            SelShape.Rect(90, 120, 150, 140));   // overlaps the third: one area
        var r = sel.Regions(Screen);
        Assert.Equal(3, r.Count);
        Assert.Equal(new PxBox(10, 12, 50, 28), r[0]);
        Assert.Equal(new PxBox(200, 10, 60, 30), r[1]);
        Assert.Equal(new PxBox(10, 100, 140, 50), r[2]);
    }

    [Fact]
    public void Selection_is_clipped_to_the_screen()
    {
        var sel = AreaSelection.Of(SelShape.Rect(-50, -50, 20, 20));
        Assert.Equal(new PxBox(0, 0, 20, 20), sel.Extent(Screen));
        Assert.Equal(400, sel.SelectedPixels(Screen));
        Assert.True(AreaSelection.Of(SelShape.Rect(500, 500, 600, 600)).Extent(Screen).IsEmpty);
    }

    [Fact]
    public void Tiny_or_flat_shapes_are_not_valid()
    {
        Assert.False(SelShape.Rect(5, 5, 6, 50).IsValid);
        Assert.False(SelShape.Poly(new[] { new SelPoint(0, 0), new SelPoint(10, 10), new SelPoint(20, 20) }).IsValid);
        Assert.True(SelShape.Poly(new[] { new SelPoint(0, 0), new SelPoint(10, 0), new SelPoint(10, 10) }).IsValid);
    }

    [Fact]
    public void Cut_blanks_the_unselected_pixels()
    {
        using var full = new SKBitmap(100, 100); full.Erase(SKColors.Red);
        var sel = AreaSelection.Of(SelShape.Ellipse(1000, 1000, 1100, 1100));   // screen origin of the capture is 1000,1000
        using var cut = SelectionImaging.Cut(full, 1000, 1000, sel, new PxBox(1000, 1000, 100, 100), SKColors.Transparent);
        Assert.Equal(SKColors.Red, cut.GetPixel(50, 50));
        Assert.Equal(0, cut.GetPixel(1, 1).Alpha);
    }

    [Fact]
    public void Quad_alone_in_a_region_is_found_for_straightening()
    {
        var quad = SelShape.Poly(new[] { new SelPoint(50, 150), new SelPoint(150, 50), new SelPoint(170, 70), new SelPoint(70, 170) });
        var sel = AreaSelection.Of(quad, SelShape.Rect(300, 10, 350, 40));
        var regions = sel.Regions(Screen);
        Assert.Same(quad, sel.QuadIn(regions.First(r => r.X < 200)));
        Assert.Null(sel.QuadIn(regions.First(r => r.X >= 300)));
    }

    [Fact]
    public void Homography_maps_the_corners()
    {
        var from = new[] { new SelPoint(10, 40), new SelPoint(90, 10), new SelPoint(100, 60), new SelPoint(20, 90) };
        var to = new[] { new SelPoint(0, 0), new SelPoint(80, 0), new SelPoint(80, 40), new SelPoint(0, 40) };
        var m = SelectionImaging.Homography(from, to);
        for (var i = 0; i < 4; i++)
        {
            var p = m.MapPoint((float)from[i].X, (float)from[i].Y);
            Assert.InRange(p.X, to[i].X - 0.01, to[i].X + 0.01);
            Assert.InRange(p.Y, to[i].Y - 0.01, to[i].Y + 0.01);
        }
    }

    static SKBitmap Lines(int w, int h, double angle)
    {
        var b = new SKBitmap(w, h); b.Erase(SKColors.White);
        using var c = new SKCanvas(b);
        c.Translate(w / 2f, h / 2f); c.RotateDegrees((float)angle); c.Translate(-w / 2f, -h / 2f);
        using var p = new SKPaint { Color = SKColors.Black };
        var rnd = new Random(3);
        for (var y = 60; y < h - 60; y += 30)
            for (var x = 60; x < w - 60; x += 14)
                if (rnd.NextDouble() > 0.2) c.DrawRect(x, y, 9, 12, p);   // "letters" on a line
        return b;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-12)]
    [InlineData(30)]
    [InlineData(-44)]
    public void Skew_of_text_lines_is_found(double angle)
    {
        using var b = Lines(600, 600, angle);
        Assert.InRange(SelectionImaging.SkewAngle(b), angle - 1, angle + 1);
    }

    [Fact]
    public void Deskew_levels_tilted_text()
    {
        using var b = Lines(600, 600, 20);
        using var level = SelectionImaging.Deskew(b, out var a);
        Assert.InRange(a, 19, 21);
        Assert.InRange(SelectionImaging.SkewAngle(level), -1, 1);
    }

    [Fact]
    public void Straighten_turns_a_45_degree_band_into_an_upright_strip()
    {
        using var b = Lines(400, 400, -45);
        var quad = new[] { new SelPoint(100, 300), new SelPoint(300, 100), new SelPoint(320, 120), new SelPoint(120, 320) };
        using var s = SelectionImaging.Straighten(b, quad);
        Assert.InRange(s.Width, 280, 285);
        Assert.InRange(s.Height, 27, 30);
    }
}
