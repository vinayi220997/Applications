using Ledge.Core;
using SkiaSharp;

namespace Ledge.Tests;

public class CaptureTests : TempDirTest
{
    static SKBitmap Solid(int w, int h, SKColor c) { var b = new SKBitmap(w, h); b.Erase(c); return b; }

    [Fact]
    public void Ocr_text_is_tidied()
    {
        var raw = "Hello world  \r\n\r\n\r\n\fSecond line\nthird\n\n";
        Assert.Equal($"Hello world{Environment.NewLine}{Environment.NewLine}Second line{Environment.NewLine}third", OcrText.Clean(raw));
    }

    [Fact]
    public void Ocr_lines_can_be_joined_into_paragraphs()
    {
        var raw = "The quick brown\nfox jumps over the\nlazy dog. Hyphen-\nated word\n\nNew para";
        Assert.Equal($"The quick brown fox jumps over the lazy dog. Hyphenated word{Environment.NewLine}{Environment.NewLine}New para", OcrText.Clean(raw, keepLines: false));
    }

    [Fact]
    public void Score_prefers_real_words_over_noise()
    {
        Assert.True(OcrText.Score("Invoice number 2024 total amount") > OcrText.Score("I~v0|c3 n#mb3r ^^ t0t@l ~~"));
        Assert.Equal(0, OcrText.Score("   "));
        Assert.True(OcrText.Score("नमस्ते दुनिया") > OcrText.Score("j| ~ ; ` ^"));
    }

    [Fact]
    public void Best_picks_the_believable_reading_and_skips_errors()
    {
        var good = new OcrOutcome { Text = "Guten Morgen, wie geht es Ihnen?", Language = "deu" };
        var bad = new OcrOutcome { Text = "G~t3n M0r| ^^ w; g#ht", Language = "eng" };
        var err = new OcrOutcome { Error = "x", Language = "fra" };
        Assert.Same(good, OcrText.Best(new[] { bad, err, good }));
        var tie1 = new OcrOutcome { Text = "same words", Language = "a" };
        var tie2 = new OcrOutcome { Text = "same words", Language = "b" };
        Assert.Same(tie1, OcrText.Best(new[] { tie1, tie2 }));
        Assert.NotNull(OcrText.Best(Array.Empty<OcrOutcome>()).Error);
    }

    [Fact]
    public void Dragged_box_is_normalized_and_clipped()
    {
        var screen = (0, 0, 1920, 1080);
        Assert.Equal((100, 50, 200, 150), Screenshots.Box(300, 200, 100, 50, screen));
        Assert.Equal((1800, 1000, 120, 80), Screenshots.Box(1800, 1000, 2500, 1300, screen));
        Assert.Null(Screenshots.Box(10, 10, 12, 40, screen));
        // a second monitor to the left (negative coordinates)
        Assert.Equal((-1280, 0, 1380, 100), Screenshots.Box(-1500, -20, 100, 100, (-1280, 0, 3200, 1080)));
    }

    [Fact]
    public void New_paths_never_overwrite()
    {
        var now = new DateTime(2026, 12, 4, 15, 42, 10);
        var a = Screenshots.NewPath(Dir, ImageFormat.Png, now);
        Assert.Equal("Screenshot 2026-12-04 154210.png", Path.GetFileName(a));
        File.WriteAllText(a, "x");
        Assert.Equal("Screenshot 2026-12-04 154210 (2).png", Path.GetFileName(Screenshots.NewPath(Dir, ImageFormat.Png, now)));
        Assert.EndsWith(".jpg", Screenshots.NewPath(Dir, ImageFormat.Jpeg, now));
        Assert.EndsWith(".webp", Screenshots.NewPath(Dir, ImageFormat.Webp, now));
    }

    [Fact]
    public void Save_in_each_format_and_list_newest_first()
    {
        using var bmp = Solid(64, 40, SKColors.Coral);
        var t = new DateTime(2026, 12, 4, 10, 0, 0);
        var paths = new List<string>();
        foreach (var f in new[] { ImageFormat.Png, ImageFormat.Jpeg, ImageFormat.Webp, ImageFormat.Bmp })
        {
            var p = Screenshots.Save(bmp, Dir, new ScreenshotOptions { Format = f, Quality = 80 }, t);
            File.SetLastWriteTime(p, t.AddMinutes(paths.Count));
            paths.Add(p);
            using var back = SKBitmap.Decode(p);
            Assert.Equal((64, 40), (back.Width, back.Height));
        }
        File.WriteAllText(Path.Combine(Dir, "notes.txt"), "not a picture");
        var list = Screenshots.List(Dir);
        Assert.Equal(4, list.Count);
        Assert.Equal(paths[3], list[0].Path);
        Assert.Empty(Screenshots.List(Path.Combine(Dir, "missing")));
    }

    [Fact]
    public void Crop_takes_the_right_pixels()
    {
        using var bmp = Solid(100, 100, SKColors.White);
        using (var c = new SKCanvas(bmp)) c.DrawRect(new SKRect(40, 30, 60, 50), new SKPaint { Color = SKColors.Red });
        using var crop = Screenshots.Crop(bmp, 40, 30, 20, 20);
        Assert.Equal((20, 20), (crop.Width, crop.Height));
        Assert.Equal(SKColors.Red, crop.GetPixel(10, 10));
    }

    [Fact]
    public void Small_pictures_are_enlarged_for_ocr()
    {
        using var small = Solid(200, 40, SKColors.White);
        using var p1 = Screenshots.PrepareForOcr(small);
        Assert.Equal((600, 120), (p1.Width, p1.Height));
        using var mid = Solid(800, 500, SKColors.White);
        using var p2 = Screenshots.PrepareForOcr(mid);
        Assert.Equal((1600, 1000), (p2.Width, p2.Height));
        using var big = Solid(1920, 1080, SKColors.White);
        using var p3 = Screenshots.PrepareForOcr(big);
        Assert.Equal((1920, 1080), (p3.Width, p3.Height));
    }

    [Fact]
    public void Ocr_history_limits_removes_and_clears_with_its_pictures()
    {
        var path = P("ocr.json");
        Directory.CreateDirectory(OcrHistory.ImageDir);
        string Img(int i) { var f = Path.Combine(OcrHistory.ImageDir, $"test-{Guid.NewGuid():N}-{i}.png"); File.WriteAllText(f, "x"); return f; }
        var h = new OcrHistory(path);
        var imgs = new List<string>();
        for (var i = 0; i < 5; i++) { var img = Img(i); imgs.Add(img); h.Add(new OcrEntry { Text = "t" + i, ImagePath = img, Time = DateTime.Now }, limit: 3); }
        Assert.Equal(new[] { "t2", "t3", "t4" }, h.Items.Select(e => e.Text));
        Assert.False(File.Exists(imgs[0])); Assert.False(File.Exists(imgs[1])); Assert.True(File.Exists(imgs[4]));
        Assert.Equal(3, new OcrHistory(path).Items.Count);
        h.Remove(h.Items[0]);
        Assert.False(File.Exists(imgs[2]));
        // a picture outside Ledge's OCR folder is never deleted
        var outside = P("mine.png"); File.WriteAllText(outside, "x");
        h.Add(new OcrEntry { Text = "x", ImagePath = outside }, 10);
        h.Clear();
        Assert.Empty(new OcrHistory(path).Items);
        Assert.True(File.Exists(outside));
        Assert.False(File.Exists(imgs[4]));
    }

    [Fact]
    public void Storage_is_measured_and_temp_cleared()
    {
        var d = P("store");
        Directory.CreateDirectory(Path.Combine(d, "sub"));
        File.WriteAllBytes(Path.Combine(d, "a.bin"), new byte[1000]);
        File.WriteAllBytes(Path.Combine(d, "sub", "b.bin"), new byte[2000]);
        var u = StorageUsage.Measure("x", d);
        Assert.Equal((3000L, 2), (u.Bytes, u.Files));
        Assert.Equal(0, StorageUsage.Measure("none", P("missing")).Bytes);
        Assert.Equal(3000, StorageUsage.ClearFolder(d));
        Assert.True(Directory.Exists(d));
        Assert.Empty(Directory.EnumerateFileSystemEntries(d));
        Assert.Equal("512 B", StorageUsage.Size(512));
        Assert.Equal("1.5 KB", StorageUsage.Size(1536));
        Assert.Equal("2 MB", StorageUsage.Size(2 * 1048576));
    }

    [Fact]
    public void Options_normalize()
    {
        var s = new ScreenshotOptions { Quality = 500, DelaySeconds = 7, Folder = "  " };
        s.Normalize();
        Assert.Equal((100, 0, ""), (s.Quality, s.DelaySeconds, s.Folder));
        Assert.EndsWith("Ledge Screenshots", s.FolderOrDefault);
        var o = new OcrOptions { HistoryLimit = 0, Language = " en-US " };
        o.Normalize();
        Assert.Equal((5, "en-US"), (o.HistoryLimit, o.Language));
    }

    [Fact]
    public void Settings_round_trip_new_tools()
    {
        var s = new LedgeSettings();
        s.Screenshot.Format = ImageFormat.Jpeg; s.Ocr.Language = "de-DE"; s.ShowNotifications = false;
        s.Save(P("s.json"));
        var back = LedgeSettings.Load(P("s.json"));
        Assert.Equal((ImageFormat.Jpeg, "de-DE", false), (back.Screenshot.Format, back.Ocr.Language, back.ShowNotifications));
        Assert.Contains("screenshot", LedgeSettings.AllSills);
        Assert.Contains("ocr", LedgeSettings.AllSills);
    }
}

public class OcrTsvTests
{
    [Fact]
    public void Tsv_rebuilds_lines_and_paragraphs_with_confidence()
    {
        var tsv = "level\tpage_num\tblock_num\tpar_num\tline_num\tword_num\tleft\ttop\twidth\theight\tconf\ttext\n" +
                  "1\t1\t0\t0\t0\t0\t0\t0\t100\t100\t-1\t\n" +
                  "5\t1\t1\t1\t1\t1\t0\t0\t10\t10\t90\tHello\n" +
                  "5\t1\t1\t1\t1\t2\t0\t0\t10\t10\t80\tworld\n" +
                  "5\t1\t1\t1\t2\t1\t0\t0\t10\t10\t70\tline2\n" +
                  "5\t1\t2\t1\t1\t1\t0\t0\t10\t10\t60\tpara\n";
        var (text, conf, lines) = OcrText.FromTsv(tsv);
        Assert.Equal("Hello world\nline2\n\npara", text);
        Assert.Equal(75, conf, 3);
        Assert.Equal(3, lines);
    }

    [Fact]
    public void Confidence_decides_when_every_reading_has_one()
    {
        var de = new OcrOutcome { Text = "Bonjour a tous, voila le cafe", Language = "deu", Confidence = 70 };
        var fr = new OcrOutcome { Text = "Bonjour à tous, voilà le café", Language = "fra", Confidence = 91 };
        Assert.Same(fr, OcrText.Best(new[] { de, fr }));
        // without confidences, the accents decide
        var de2 = new OcrOutcome { Text = de.Text, Language = "deu" }; var fr2 = new OcrOutcome { Text = fr.Text, Language = "fra" };
        Assert.Same(fr2, OcrText.Best(new[] { de2, fr2 }));
    }
}
