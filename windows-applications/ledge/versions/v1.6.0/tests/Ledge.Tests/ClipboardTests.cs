using Ledge.Core;

namespace Ledge.Tests;

public class ClipClassifierTests
{
    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("  http://example.com/path?q=1  ", true)]
    [InlineData("https://sub.example.co.uk:8080/x#y", true)]
    [InlineData("ftp://example.com", false)]
    [InlineData("http://localhost:3000", false)]
    [InlineData("example.com", false)]
    [InlineData("https://exa mple.com", false)]
    [InlineData("see https://example.com", false)]
    [InlineData("", false)]
    public void IsUrl(string text, bool expected) => Assert.Equal(expected, ClipClassifier.IsUrl(text));

    [Theory]
    [InlineData("#fff")]
    [InlineData("#FFAA00")]
    [InlineData("#abcd")]
    [InlineData("#11223344")]
    [InlineData("rgb(1, 2, 3)")]
    [InlineData("RGBA(10,20,30,0.5)")]
    [InlineData("rgba(10,20,30,1)")]
    [InlineData("rgba(10,20,30,.25)")]
    public void ClassifiesColors(string text) => Assert.Equal(ClipKind.Color, ClipClassifier.ClassifyText(text));

    [Theory]
    [InlineData("#ff")]
    [InlineData("#12345")]
    [InlineData("#gggggg")]
    [InlineData("rgb(1,2)")]
    [InlineData("hello")]
    public void NonColorsAreText(string text) => Assert.Equal(ClipKind.Text, ClipClassifier.ClassifyText(text));

    [Fact]
    public void ClassifiesUrl() => Assert.Equal(ClipKind.Url, ClipClassifier.ClassifyText("https://example.com"));

    [Theory]
    [InlineData("Passw0rd!", true)]
    [InlineData("aB3$aB3$", true)]
    [InlineData("Abcdef1_", true)]
    [InlineData("passw0rd!", false)]   // no upper
    [InlineData("PASSW0RD!", false)]   // no lower
    [InlineData("Password!", false)]   // no digit
    [InlineData("Passw0rds", false)]   // no symbol
    [InlineData("Pa0!", false)]        // too short
    [InlineData("Pass w0rd!", false)]  // whitespace
    [InlineData("Https://Ab1.com/!", false)] // url-ish
    public void LooksLikePassword(string text, bool expected) => Assert.Equal(expected, ClipClassifier.LooksLikePassword(text));

    [Fact]
    public void Password_LengthBounds()
    {
        var core = "aA1!";
        Assert.True(ClipClassifier.LooksLikePassword(core + new string('x', 124)));   // 128
        Assert.False(ClipClassifier.LooksLikePassword(core + new string('x', 125)));  // 129
        Assert.True(ClipClassifier.LooksLikePassword(core + new string('x', 4)));     // 8
        Assert.False(ClipClassifier.LooksLikePassword(core + new string('x', 3)));    // 7
    }

    [Fact]
    public void FromText_PicksKindAndSensitive()
    {
        Assert.Equal(ClipKind.Html, ClipClassifier.FromText("hi", html: "<b>hi</b>").Kind);
        Assert.Equal(ClipKind.Rtf, ClipClassifier.FromText("hi", rtf: "{\\rtf}").Kind);
        Assert.Equal(ClipKind.Url, ClipClassifier.FromText("https://a.com", html: "<a>").Kind);
        Assert.Equal("<b>hi</b>", ClipClassifier.FromText("hi", html: "<b>hi</b>").RichData);
        Assert.True(ClipClassifier.FromText("Passw0rd!").Sensitive);
        Assert.False(ClipClassifier.FromText("hello").Sensitive);
    }

    [Fact]
    public void Preview_MasksSensitive_AndTruncates()
    {
        var item = ClipClassifier.FromText("Passw0rd!");
        Assert.Equal(new string('•', 9), item.Preview(true));
        Assert.Equal("Passw0rd!", item.Preview(false));
        var longText = new ClipItem { Kind = ClipKind.Text, Text = new string('a', 300) };
        Assert.Equal(121, longText.Preview(false).Length);
        Assert.Equal("a b", new ClipItem { Kind = ClipKind.Text, Text = "a\nb" }.Preview(false));
    }

    [Fact]
    public void Preview_FilesAndImages()
    {
        Assert.Equal("/x/a.txt", new ClipItem { Kind = ClipKind.Files, Files = new() { "/x/a.txt" } }.Preview(false));
        Assert.Equal("2 files: a.txt, b.txt", new ClipItem { Kind = ClipKind.Files, Files = new() { "/x/a.txt", "/x/b.txt" } }.Preview(false));
        Assert.Equal("Image 10×20", new ClipItem { Kind = ClipKind.Image, ImageWidth = 10, ImageHeight = 20 }.Preview(false));
    }
}

public class ClipboardHistoryTests : TempDirTest
{
    ClipboardHistory New(int limit = 100) => new(limit, P("clipboard.json"));
    static ClipItem T(string text, DateTime when) => new() { Kind = ClipKind.Text, Text = text, Copied = when };
    static readonly DateTime T0 = new(2026, 1, 1, 10, 0, 0);

    [Fact]
    public void Add_NewestFirst()
    {
        var h = New();
        h.Add(T("a", T0)); h.Add(T("b", T0.AddMinutes(1)));
        Assert.Equal(new[] { "b", "a" }, h.Items.Select(i => i.Text));
    }

    [Fact]
    public void Add_Duplicate_MovesToTop_WithoutDuplicating()
    {
        var h = New();
        h.Add(T("a", T0)); h.Add(T("b", T0.AddMinutes(1)));
        var again = h.Add(T("a", T0.AddMinutes(2)));
        Assert.Equal(2, h.Items.Count);
        Assert.Equal("a", h.Items[0].Text);
        Assert.Same(h.Items[0], h.Items.First(i => i.Text == "a"));
        Assert.Equal(T0.AddMinutes(2), again.Copied);
    }

    [Fact]
    public void Add_EmptyText_IsIgnored()
    {
        var h = New();
        h.Add(T("", T0));
        h.Add(new ClipItem { Kind = ClipKind.Url, Text = null });
        Assert.Empty(h.Items);
    }

    [Fact]
    public void Limit_TrimsOldestUnpinned()
    {
        var h = New(2);
        h.Add(T("a", T0)); h.Add(T("b", T0.AddMinutes(1))); h.Add(T("c", T0.AddMinutes(2)));
        Assert.Equal(new[] { "c", "b" }, h.Items.Select(i => i.Text));
    }

    [Fact]
    public void Limit_NeverTrimsPinned()
    {
        var h = New(1);
        var a = h.Add(T("a", T0));
        h.TogglePin(a.Id);
        h.Add(T("b", T0.AddMinutes(1))); h.Add(T("c", T0.AddMinutes(2)));
        Assert.Equal(new[] { "a", "c" }, h.Items.Select(i => i.Text));
    }

    [Fact]
    public void Pinned_SortFirst_AndUnpinRestoresOrder()
    {
        var h = New();
        var a = h.Add(T("a", T0)); h.Add(T("b", T0.AddMinutes(1)));
        h.TogglePin(a.Id);
        Assert.Equal("a", h.Items[0].Text);
        h.TogglePin(a.Id);
        Assert.Equal("b", h.Items[0].Text);
        Assert.False(h.Items.First(i => i.Text == "a").Pinned);
    }

    [Fact]
    public void TogglePin_UnknownId_IsNoOp()
    {
        var h = New();
        h.Add(T("a", T0));
        h.TogglePin("missing");
        Assert.False(h.Items[0].Pinned);
    }

    [Fact]
    public void Remove_DeletesItem()
    {
        var h = New();
        var a = h.Add(T("a", T0)); h.Add(T("b", T0.AddMinutes(1)));
        h.Remove(a.Id);
        Assert.Equal(new[] { "b" }, h.Items.Select(i => i.Text));
        h.Remove("missing");
        Assert.Single(h.Items);
    }

    [Fact]
    public void Clear_KeepsPinned()
    {
        var h = New();
        var a = h.Add(T("a", T0)); h.Add(T("b", T0.AddMinutes(1)));
        h.TogglePin(a.Id);
        h.Clear();
        Assert.Equal(new[] { "a" }, h.Items.Select(i => i.Text));
    }

    [Fact]
    public void Search_MatchesCaseInsensitive_AndSkipsSensitive()
    {
        var h = New();
        h.Add(ClipClassifier.FromText("Hello World"));
        h.Add(ClipClassifier.FromText("Secret1!Hello"));
        Assert.True(h.Items.First(i => i.Text == "Secret1!Hello").Sensitive);
        var r = h.Search("hello");
        Assert.Single(r);
        Assert.Equal("Hello World", r[0].Text);
        Assert.Empty(h.Search("secret"));
    }

    [Fact]
    public void Search_BlankQuery_ReturnsEverything()
    {
        var h = New();
        h.Add(T("a", T0)); h.Add(ClipClassifier.FromText("Secret1!Hello"));
        Assert.Equal(2, h.Search("").Count);
        Assert.Equal(2, h.Search(null).Count);
    }

    [Fact]
    public void Persistence_Reloads()
    {
        var h = New();
        var a = h.Add(T("a", T0)); h.Add(T("b", T0.AddMinutes(1)));
        h.TogglePin(a.Id);
        var h2 = New();
        Assert.Equal(new[] { "a", "b" }, h2.Items.Select(i => i.Text));
        Assert.True(h2.Items[0].Pinned);
    }

    [Fact]
    public void Persistence_CorruptFile_StartsEmpty()
    {
        File.WriteAllText(P("clipboard.json"), "garbage");
        Assert.Empty(New().Items);
    }

    [Fact]
    public void Changed_IsRaised()
    {
        var h = New();
        var n = 0;
        h.Changed += () => n++;
        var a = h.Add(T("a", T0));
        h.TogglePin(a.Id);
        h.Remove(a.Id);
        Assert.Equal(3, n);
    }

    [Fact]
    public void Images_SavedByHash_AndDeduplicated()
    {
        var h = New();
        var png = new byte[] { 1, 2, 3, 4 };
        var n1 = h.SaveImage(png);
        var n2 = h.SaveImage(png);
        Assert.Equal(n1, n2);
        Assert.EndsWith(".png", n1);
        Assert.True(File.Exists(Path.Combine(h.ImageDir, n1)));
        Assert.NotEqual(n1, h.SaveImage(new byte[] { 9 }));
    }

    [Fact]
    public void Images_DeletedWhenRemoved_OrTrimmed_OrCleared()
    {
        var h = New(1);
        var f1 = h.SaveImage(new byte[] { 1 });
        var f2 = h.SaveImage(new byte[] { 2 });
        var f3 = h.SaveImage(new byte[] { 3 });
        var i1 = h.Add(new ClipItem { Kind = ClipKind.Image, ImageFile = f1, Copied = T0 });
        h.Add(new ClipItem { Kind = ClipKind.Image, ImageFile = f2, Copied = T0.AddMinutes(1) });
        Assert.False(File.Exists(Path.Combine(h.ImageDir, f1)));   // trimmed
        Assert.True(File.Exists(Path.Combine(h.ImageDir, f2)));
        var i3 = h.Add(new ClipItem { Kind = ClipKind.Image, ImageFile = f3, Copied = T0.AddMinutes(2) });
        Assert.False(File.Exists(Path.Combine(h.ImageDir, f2)));
        h.Remove(i3.Id);
        Assert.False(File.Exists(Path.Combine(h.ImageDir, f3)));
        Assert.NotNull(i1);
    }

    [Fact]
    public void Images_Clear_DeletesFilesButNotPinned()
    {
        var h = New();
        var f1 = h.SaveImage(new byte[] { 1 });
        var f2 = h.SaveImage(new byte[] { 2 });
        var a = h.Add(new ClipItem { Kind = ClipKind.Image, ImageFile = f1, Copied = T0 });
        h.Add(new ClipItem { Kind = ClipKind.Image, ImageFile = f2, Copied = T0.AddMinutes(1) });
        h.TogglePin(a.Id);
        h.Clear();
        Assert.True(File.Exists(Path.Combine(h.ImageDir, f1)));
        Assert.False(File.Exists(Path.Combine(h.ImageDir, f2)));
    }

    [Fact]
    public void Files_DedupeByPathList()
    {
        var h = New();
        h.Add(new ClipItem { Kind = ClipKind.Files, Files = new() { "/a", "/b" }, Copied = T0 });
        h.Add(new ClipItem { Kind = ClipKind.Files, Files = new() { "/a", "/b" }, Copied = T0.AddMinutes(1) });
        h.Add(new ClipItem { Kind = ClipKind.Files, Files = new() { "/a" }, Copied = T0.AddMinutes(2) });
        Assert.Equal(2, h.Items.Count);
    }
}
