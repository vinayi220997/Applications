using Ledge.Core;

namespace Ledge.Tests;

public class CustomRatioTests
{
    [Theory]
    [InlineData(3, 4, "3:4")] [InlineData(16, 9, "16:9")] [InlineData(5, 7, "5:7")] [InlineData(2, 3, "2:3")]
    [InlineData(21, 9, "21:9")]
    public void Name_IsTheTwoNumbers(int w, int h, string name) => Assert.Equal(name, CropMath.RatioName(w, h));

    [Theory]
    [InlineData(6, 8, "3:4")] [InlineData(1920, 1080, "16:9")] [InlineData(7, 7, "1:1")]
    public void Reduced_IsLowestTerms(int w, int h, string r) => Assert.Equal(r, CropMath.Reduced(w, h));

    [Fact]
    public void Add_SavesNewRatiosAndRefusesDuplicatesAndBuiltIns()
    {
        var saved = new List<string>();
        Assert.True(CropMath.TryAddRatio(saved, 5, 7, out var n, out _));
        Assert.Equal("5:7", n);
        Assert.True(CropMath.TryAddRatio(saved, 21, 9, out _, out _));
        Assert.False(CropMath.TryAddRatio(saved, 10, 14, out var dup, out var err));  // same as 5:7
        Assert.Equal("5:7", dup); Assert.Contains("already saved", err);
        Assert.False(CropMath.TryAddRatio(saved, 3, 4, out _, out err));            // built in
        Assert.Contains("built-in", err);
        Assert.False(CropMath.TryAddRatio(saved, 42, 18, out var same, out _));     // = 21:9
        Assert.Equal("21:9", same);
        Assert.False(CropMath.TryAddRatio(saved, 32, 18, out _, out _));            // = 16:9, built in
        Assert.False(CropMath.TryAddRatio(saved, 0, 4, out _, out _));
        Assert.False(CropMath.TryAddRatio(saved, 4, 1001, out _, out _));
        Assert.Equal(new[] { "5:7", "21:9" }, saved);
    }

    [Fact]
    public void Parse_AndClean()
    {
        Assert.Equal((5, 7), CropMath.ParseRatio("5:7"));
        Assert.Null(CropMath.ParseRatio("5x7"));
        Assert.Null(CropMath.ParseRatio("0:3"));
        Assert.Equal(new[] { "5:7", "21:9" }, CropMath.CleanRatios(new[] { "5:7", "bad", "10:14", "16:9", "21:9", "" }));
    }

    [Fact]
    public void Settings_KeepSavedRatiosAcrossRestart()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ledge-ratio-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "settings.json");
        var s = new LedgeSettings();
        s.CustomCropRatios.Add("5:7"); s.CustomCropRatios.Add("10:14");
        s.Normalize();
        JsonStore.Save(file, s);
        var back = JsonStore.Load<LedgeSettings>(file);
        back.Normalize();
        Assert.Equal(new[] { "5:7" }, back.CustomCropRatios);
    }
}
