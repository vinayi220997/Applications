using System.IO.Compression;
using Ledge.Core;

namespace Ledge.Tests;

public class TextSearchTests : TempDirTest
{
    [Fact] public void Literal_IsCaseInsensitiveByDefault() =>
        Assert.Equal(2, TextSearch.Find("Cat cat", "CAT", SearchMode.Literal).Count);

    [Fact] public void Literal_MatchCase() =>
        Assert.Single(TextSearch.Find("Cat cat", "cat", SearchMode.Literal, matchCase: true));

    [Fact] public void Literal_WholeWord()
    {
        var hits = TextSearch.Find("cat concat cat.", "cat", SearchMode.Literal, wholeWord: true);
        Assert.Equal(2, hits.Count);
    }

    [Fact] public void Literal_EscapesRegexCharacters() =>
        Assert.Single(TextSearch.Find("a.b axb", "a.b", SearchMode.Literal));

    [Fact] public void Literal_WholeWordWithSpecialChars_DoesNotThrow() =>
        Assert.NotNull(TextSearch.Find("price (5)", "(5)", SearchMode.Literal, wholeWord: true));

    [Fact] public void Regex_Matches()
    {
        var hits = TextSearch.Find("a1 b22 c333", @"\d+", SearchMode.Regex);
        Assert.Equal(new[] { "1", "22", "333" }, hits.Select(h => h.Match));
    }

    [Fact] public void Regex_Invalid_ThrowsFormatException() =>
        Assert.Throws<FormatException>(() => TextSearch.Find("abc", "(", SearchMode.Regex));

    [Fact] public void Regex_WholeWord() =>
        Assert.Single(TextSearch.Find("foo foobar", "foo|bar", SearchMode.Regex, wholeWord: true));

    [Fact] public void Regex_ZeroLengthMatchesSkipped() =>
        Assert.Empty(TextSearch.Find("abc", "x*", SearchMode.Regex));

    [Fact] public void Regex_MultilineAnchors() =>
        Assert.Equal(2, TextSearch.Find("ab\nab", "^ab$", SearchMode.Regex).Count);

    [Theory]
    [InlineData("", "a")]
    [InlineData("abc", "")]
    public void EmptyInput_NoHits(string text, string q)
    {
        Assert.Empty(TextSearch.Find(text, q, SearchMode.Literal));
        Assert.Empty(TextSearch.Find(text, q, SearchMode.Similar));
    }

    [Fact] public void LineNumbers_AreOneBased()
    {
        var hits = TextSearch.Find("x\nfoo\n\nfoo", "foo", SearchMode.Literal);
        Assert.Equal(new[] { 2, 4 }, hits.Select(h => h.Line));
    }

    [Fact] public void LineNumbers_CrLf()
    {
        var hits = TextSearch.Find("a\r\nb\r\nfoo", "foo", SearchMode.Literal);
        Assert.Equal(3, hits[0].Line);
    }

    [Fact] public void Hit_IndexAndLength()
    {
        var h = TextSearch.Find("hello world", "world", SearchMode.Literal)[0];
        Assert.Equal(6, h.Index);
        Assert.Equal(5, h.Length);
        Assert.Equal("world", h.Match);
    }

    [Fact] public void Max_LimitsResults() =>
        Assert.Equal(3, TextSearch.Find("a a a a a", "a", SearchMode.Literal, max: 3).Count);

    [Fact] public void Context_ShortText_NoEllipsis() =>
        Assert.Equal("hello world", TextSearch.Find("hello world", "world", SearchMode.Literal)[0].Context);

    [Fact] public void Context_LongText_HasEllipsesBothSides()
    {
        var text = new string('a', 100) + "NEEDLE" + new string('b', 100);
        var c = TextSearch.Find(text, "needle", SearchMode.Literal)[0].Context;
        Assert.StartsWith("…", c);
        Assert.EndsWith("…", c);
        Assert.Contains("NEEDLE", c);
    }

    [Fact] public void Context_AtStart_OnlyTrailingEllipsis()
    {
        var c = TextSearch.Find("NEEDLE" + new string('b', 100), "needle", SearchMode.Literal)[0].Context;
        Assert.DoesNotContain("…", c[..1]);
        Assert.EndsWith("…", c);
    }

    [Fact] public void Context_NewlinesReplacedBySpaces()
    {
        var c = TextSearch.Find("one\r\ntwo\nthree", "two", SearchMode.Literal)[0].Context;
        Assert.DoesNotContain('\n', c);
        Assert.DoesNotContain('\r', c);
    }

    [Fact] public void Similar_FindsTypo()
    {
        var hits = TextSearch.Find("The quick brown fox", "quikc", SearchMode.Similar, threshold: 0.5);
        Assert.Contains(hits, h => h.Match == "quick");
    }

    [Fact] public void Similar_ThresholdExcludesDistantWords()
    {
        var hits = TextSearch.Find("The quick brown fox", "quikc", SearchMode.Similar, threshold: 0.95);
        Assert.Empty(hits);
    }

    [Fact] public void Similar_ExactMatchScoresOne()
    {
        var h = TextSearch.Find("alpha beta", "beta", SearchMode.Similar)[0];
        Assert.Equal(1.0, h.Score, 6);
        Assert.Equal("beta", h.Match);
    }

    [Fact] public void Similar_SortedByScoreDescending()
    {
        var hits = TextSearch.Find("hello hallo hxllo", "hello", SearchMode.Similar, threshold: 0.5);
        Assert.Equal("hello", hits[0].Match);
        for (var i = 1; i < hits.Count; i++) Assert.True(hits[i - 1].Score >= hits[i].Score);
    }

    [Fact] public void Similar_IgnoresCaseByDefault() =>
        Assert.Contains(TextSearch.Find("HELLO", "hello", SearchMode.Similar), h => h.Match == "HELLO");

    [Fact] public void Similar_MatchCase_Differs() =>
        Assert.Empty(TextSearch.Find("HELLO", "hello", SearchMode.Similar, matchCase: true));

    [Fact] public void Similar_MultiWordQuery_UsesWordWindow()
    {
        var hits = TextSearch.Find("the quick brown fox", "quick brwn", SearchMode.Similar, threshold: 0.7);
        Assert.Contains(hits, h => h.Match == "quick brown");
    }

    [Fact] public void Similar_ReportsLine()
    {
        var h = TextSearch.Find("one\ntwo\nthree", "thre", SearchMode.Similar, threshold: 0.7)[0];
        Assert.Equal(3, h.Line);
    }

    [Fact] public void Similar_MaxApplies() =>
        Assert.Single(TextSearch.Find("cat cat cat", "cat", SearchMode.Similar, max: 1));

    [Theory]
    [InlineData("", "", 0)]
    [InlineData("abc", "", 3)]
    [InlineData("", "abc", 3)]
    [InlineData("kitten", "sitting", 3)]
    [InlineData("flaw", "lawn", 2)]
    [InlineData("same", "same", 0)]
    [InlineData("ab", "ba", 2)]
    public void Levenshtein_KnownValues(string a, string b, int d) => Assert.Equal(d, TextSearch.Levenshtein(a, b));

    [Theory]
    [InlineData("", "", 1.0)]
    [InlineData("abc", "abc", 1.0)]
    [InlineData("abc", "xyz", 0.0)]
    [InlineData("abcd", "abce", 0.75)]
    [InlineData("kitten", "sitting", 1 - 3.0 / 7)]
    public void Similarity_KnownValues(string a, string b, double s) => Assert.Equal(s, TextSearch.Similarity(a, b), 9);

    [Fact] public void ReadDocument_Txt()
    {
        File.WriteAllText(P("a.txt"), "hello\nworld");
        Assert.Equal("hello\nworld", TextSearch.ReadDocument(P("a.txt")));
    }

    [Fact] public void ReadDocument_UnknownExtension_ReadsAsText()
    {
        File.WriteAllText(P("a.log"), "log line");
        Assert.Equal("log line", TextSearch.ReadDocument(P("a.log")));
    }

    string MakeDocx(string name, string bodyXml)
    {
        var path = P(name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        var e = zip.CreateEntry("word/document.xml");
        using var w = new StreamWriter(e.Open());
        w.Write("<?xml version=\"1.0\"?><w:document xmlns:w=\"x\"><w:body>" + bodyXml + "</w:body></w:document>");
        return path;
    }

    [Fact] public void ReadDocument_Docx_ExtractsParagraphText()
    {
        var p = MakeDocx("a.docx", "<w:p><w:r><w:t>Hello</w:t></w:r></w:p>");
        Assert.Equal("Hello", TextSearch.ReadDocument(p).Trim());
    }

    [Fact] public void ReadDocument_Docx_ParagraphsAndTabsAndEntities()
    {
        var p = MakeDocx("b.docx", "<w:p><w:r><w:t>A</w:t><w:tab/><w:t>B &amp; C</w:t></w:r></w:p><w:p><w:r><w:t>Two</w:t></w:r></w:p>");
        Assert.Equal("A\tB & C\nTwo\n", TextSearch.ReadDocument(p));
    }

    [Fact] public void ReadDocument_Docx_WithoutDocumentXml_Throws()
    {
        var path = P("bad.docx");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) zip.CreateEntry("other.xml");
        Assert.Throws<InvalidDataException>(() => TextSearch.ReadDocument(path));
    }

    [Fact] public void ReadDocument_Docx_IsSearchable()
    {
        var p = MakeDocx("c.docx", "<w:p><w:r><w:t>first</w:t></w:r></w:p><w:p><w:r><w:t>second target</w:t></w:r></w:p>");
        var hit = TextSearch.Find(TextSearch.ReadDocument(p), "target", SearchMode.Literal)[0];
        Assert.Equal(2, hit.Line);
    }
}
