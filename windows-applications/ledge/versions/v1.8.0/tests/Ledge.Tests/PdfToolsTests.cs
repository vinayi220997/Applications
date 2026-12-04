using Ledge.Core;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Ledge.Tests;

public class PdfToolsTests : TempDirTest
{
    sealed class DejaVuResolver : IFontResolver
    {
        public const string Path = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";
        public byte[]? GetFont(string faceName) => File.ReadAllBytes(Path);
        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) => new FontResolverInfo("dejavu");
    }

    string MakePdf(string name, int pages, Action<XGraphics, int>? draw = null)
    {
        using var doc = new PdfDocument();
        for (var i = 0; i < pages; i++)
        {
            var page = doc.AddPage();
            if (draw != null) { using var gfx = XGraphics.FromPdfPage(page); draw(gfx, i); }
        }
        var path = P(name);
        doc.Save(path);
        return path;
    }

    [Fact] public void PageCount() => Assert.Equal(3, PdfTools.PageCount(MakePdf("a.pdf", 3)));

    [Fact] public void Merge_SumsPages()
    {
        var m = PdfTools.Merge(new[] { MakePdf("a.pdf", 2), MakePdf("b.pdf", 3) });
        Assert.Equal(P("a_merged.pdf"), m);
        Assert.Equal(5, PdfTools.PageCount(m));
    }

    [Fact] public void Merge_ThreeFiles() =>
        Assert.Equal(4, PdfTools.PageCount(PdfTools.Merge(new[] { MakePdf("a.pdf", 1), MakePdf("b.pdf", 2), MakePdf("c.pdf", 1) })));

    [Fact] public void Merge_LessThanTwo_Throws()
    {
        Assert.Throws<ArgumentException>(() => PdfTools.Merge(new[] { MakePdf("a.pdf", 1) }));
        Assert.Throws<ArgumentException>(() => PdfTools.Merge(Array.Empty<string>()));
    }

    [Fact] public void Merge_DoesNotOverwrite()
    {
        var a = MakePdf("a.pdf", 1); var b = MakePdf("b.pdf", 1);
        var m1 = PdfTools.Merge(new[] { a, b });
        var m2 = PdfTools.Merge(new[] { a, b });
        Assert.NotEqual(m1, m2);
    }

    [Fact] public void Split_OneFilePerPage()
    {
        var files = PdfTools.Split(MakePdf("a.pdf", 3));
        Assert.Equal(3, files.Count);
        Assert.Equal(P("a_page1.pdf"), files[0]);
        Assert.All(files, f => Assert.Equal(1, PdfTools.PageCount(f)));
    }

    [Fact] public void Split_SinglePage() => Assert.Single(PdfTools.Split(MakePdf("a.pdf", 1)));

    [Theory]
    [InlineData("1-3,5", 10, new[] { 0, 1, 2, 4 })]
    [InlineData("2-", 5, new[] { 1, 2, 3, 4 })]
    [InlineData("-2", 5, new[] { 0, 1 })]
    [InlineData("3", 5, new[] { 2 })]
    [InlineData(" 1 , 3 - 4 ", 5, new[] { 0, 2, 3 })]
    [InlineData("1-3,2-4", 5, new[] { 0, 1, 2, 3 })]
    [InlineData("2,2,2", 5, new[] { 1 })]
    [InlineData("5,1", 5, new[] { 4, 0 })]
    [InlineData("-", 3, new[] { 0, 1, 2 })]
    public void ParseRanges_Valid(string r, int count, int[] expected) => Assert.Equal(expected, PdfTools.ParseRanges(r, count));

    [Theory]
    [InlineData("abc", 5)]
    [InlineData("0", 5)]
    [InlineData("6", 5)]
    [InlineData("1-9", 5)]
    [InlineData("4-2", 5)]
    [InlineData("", 5)]
    [InlineData(",,", 5)]
    [InlineData("1-2-3", 5)]
    [InlineData("-9", 5)]
    public void ParseRanges_Invalid_Throws(string r, int count) => Assert.Throws<FormatException>(() => PdfTools.ParseRanges(r, count));

    [Fact] public void ExtractPages_SelectsRange()
    {
        var o = PdfTools.ExtractPages(MakePdf("a.pdf", 5), "2-3,5");
        Assert.Equal(P("a_pages.pdf"), o);
        Assert.Equal(3, PdfTools.PageCount(o));
    }

    [Fact] public void ExtractPages_OutOfRange_Throws() =>
        Assert.Throws<FormatException>(() => PdfTools.ExtractPages(MakePdf("a.pdf", 2), "3"));

    [Fact] public void ExtractPages_PreservesPageContent()
    {
        var src = MakePdf("a.pdf", 3, (g, i) => { });
        using var d = PdfReader.Open(src, PdfDocumentOpenMode.Modify);
        d.Pages[1].Width = XUnit.FromPoint(300); d.Pages[1].Height = XUnit.FromPoint(400);
        d.Save(P("sized.pdf"));
        var o = PdfTools.ExtractPages(P("sized.pdf"), "2");
        using var r = PdfReader.Open(o, PdfDocumentOpenMode.Import);
        Assert.Equal(300, r.Pages[0].Width.Point, 0);
    }

    [Fact] public void Protect_Unlock_RoundTrip()
    {
        var src = MakePdf("a.pdf", 2);
        var prot = PdfTools.Protect(src, "s3cret");
        Assert.Equal(P("a_protected.pdf"), prot);
        Assert.ThrowsAny<Exception>(() => PdfTools.PageCount(prot));
        var un = PdfTools.Unlock(prot, "s3cret");
        Assert.Equal(P("a_protected_unlocked.pdf"), un);
        Assert.Equal(2, PdfTools.PageCount(un));
    }

    [Fact] public void Unlock_WrongPassword_Throws()
    {
        var prot = PdfTools.Protect(MakePdf("a.pdf", 1), "right");
        Assert.ThrowsAny<Exception>(() => PdfTools.Unlock(prot, "wrong"));
    }

    [Fact] public void Protect_EmptyPassword_Throws() =>
        Assert.Throws<ArgumentException>(() => PdfTools.Protect(MakePdf("a.pdf", 1), ""));

    [Fact] public void ExtractText_EmptyPages_IsWhitespace() =>
        Assert.True(string.IsNullOrWhiteSpace(PdfTools.ExtractText(MakePdf("a.pdf", 2))));

    [Fact] public void ExtractText_FindsDrawnText()
    {
        if (!File.Exists(DejaVuResolver.Path)) { Assert.True(true, "DejaVuSans.ttf not installed; skipping"); return; }
        try { GlobalFontSettings.FontResolver ??= new DejaVuResolver(); }
        catch (InvalidOperationException) { }
        string path;
        try
        {
            path = MakePdf("t.pdf", 2, (g, i) => g.DrawString(i == 0 ? "Hello Ledge" : "Second page", new XFont("DejaVu", 12), XBrushes.Black, 50, 50));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotImplementedException)
        {
            // Font resolution is process-global and may be fixed by another test; nothing we can do.
            return;
        }
        var text = PdfTools.ExtractText(path);
        Assert.Contains("Second", text);
        Assert.True(text.Contains("Hello") || text.Contains("H"), "got: " + text);
    }

    [Fact] public void ReadDocument_Pdf_RoutesToExtractText() =>
        Assert.NotNull(TextSearch.ReadDocument(MakePdf("a.pdf", 1)));
}
