using Ledge.Core;

namespace Ledge.Tests;

public class RgbaTests
{
    [Theory]
    [InlineData("#FF8000", 255, 128, 0, 255)]
    [InlineData("ff8000", 255, 128, 0, 255)]
    [InlineData("#f80", 255, 136, 0, 255)]
    [InlineData("  #000  ", 0, 0, 0, 255)]
    [InlineData("#80FF0000", 255, 0, 0, 128)]
    [InlineData("rgb(1, 2, 3)", 1, 2, 3, 255)]
    [InlineData("RGB(255,255,255)", 255, 255, 255, 255)]
    [InlineData("rgba(10, 20, 30, 0.5)", 10, 20, 30, 128)]
    [InlineData("rgba(10,20,30,1)", 10, 20, 30, 255)]
    [InlineData("rgba(10,20,30,0)", 10, 20, 30, 0)]
    [InlineData("rgba(10,20,30,5)", 10, 20, 30, 255)]
    public void TryParse_Valid(string text, int r, int g, int b, int a)
    {
        Assert.True(Rgba.TryParse(text, out var c));
        Assert.Equal(new Rgba((byte)r, (byte)g, (byte)b, (byte)a), c);
    }

    [Theory]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#gg0000")]
    [InlineData("rgb(256,0,0)")]
    [InlineData("rgb(1,2)")]
    [InlineData("red")]
    [InlineData("hsl(0,0%,0%)")]
    public void TryParse_Invalid(string text)
    {
        Assert.False(Rgba.TryParse(text, out var c));
        Assert.Equal(default, c);
    }

    [Fact]
    public void Hex_Opaque_And_WithAlpha()
    {
        Assert.Equal("#FF8000", new Rgba(255, 128, 0).Hex);
        Assert.Equal("#000A0B", new Rgba(0, 10, 11).Hex);
        Assert.Equal("#80FF0000", new Rgba(255, 0, 0, 128).Hex);
    }

    [Fact]
    public void Hex_RoundTrips()
    {
        var c = new Rgba(12, 34, 56, 78);
        Assert.True(Rgba.TryParse(c.Hex, out var back));
        Assert.Equal(c, back);
    }

    [Fact]
    public void Rgb_Formats()
    {
        Assert.Equal("rgb(255, 128, 0)", new Rgba(255, 128, 0).Rgb);
        Assert.Equal("rgba(255, 0, 0, 0.5)", new Rgba(255, 0, 0, 128).Rgb);
        Assert.Equal("rgba(0, 0, 0, 0)", new Rgba(0, 0, 0, 0).Rgb);
    }

    [Theory]
    [InlineData(255, 0, 0, "hsl(0, 100%, 50%)")]
    [InlineData(0, 255, 0, "hsl(120, 100%, 50%)")]
    [InlineData(0, 0, 255, "hsl(240, 100%, 50%)")]
    [InlineData(255, 255, 255, "hsl(0, 0%, 100%)")]
    [InlineData(0, 0, 0, "hsl(0, 0%, 0%)")]
    [InlineData(128, 128, 128, "hsl(0, 0%, 50%)")]
    [InlineData(255, 0, 255, "hsl(300, 100%, 50%)")]
    [InlineData(255, 255, 0, "hsl(60, 100%, 50%)")]
    [InlineData(0, 128, 0, "hsl(120, 100%, 25%)")]
    public void Hsl(int r, int g, int b, string expected) => Assert.Equal(expected, new Rgba((byte)r, (byte)g, (byte)b).Hsl);
}
