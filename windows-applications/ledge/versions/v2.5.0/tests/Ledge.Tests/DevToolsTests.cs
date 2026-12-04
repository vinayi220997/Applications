using Ledge.Core;

namespace Ledge.Tests;

public class DevToolsJsonTests
{
    const string Src = "{\"a\":1,\"b\":[1,2],\"c\":{\"d\":\"x\"}}";
    static string N(string s) => s.Replace("\r\n", "\n");

    [Fact]
    public void FormatJson_TwoSpaces() =>
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": [\n    1,\n    2\n  ],\n  \"c\": {\n    \"d\": \"x\"\n  }\n}", N(DevTools.FormatJson(Src)));

    [Fact]
    public void FormatJson_FourSpaces() =>
        Assert.Equal("{\n    \"a\": 1,\n    \"b\": [\n        1,\n        2\n    ],\n    \"c\": {\n        \"d\": \"x\"\n    }\n}", N(DevTools.FormatJson(Src, Indent.FourSpaces)));

    [Fact]
    public void FormatJson_Tab() =>
        Assert.Equal("{\n\t\"a\": 1,\n\t\"b\": [\n\t\t1,\n\t\t2\n\t],\n\t\"c\": {\n\t\t\"d\": \"x\"\n\t}\n}", N(DevTools.FormatJson(Src, Indent.Tab)));

    [Fact]
    public void FormatJson_Minified() =>
        Assert.Equal(Src, DevTools.FormatJson("{ \"a\" : 1, \"b\": [1, 2], \"c\": { \"d\": \"x\" } }", Indent.Minified));

    [Fact]
    public void FormatJson_KeepsUnicodeAndHtmlChars() =>
        Assert.Equal("{\"s\":\"é<>&\"}", DevTools.FormatJson("{\"s\":\"é<>&\"}", Indent.Minified));

    [Fact]
    public void FormatJson_AllowsCommentsAndTrailingCommas() =>
        Assert.Equal("[1,2]", DevTools.FormatJson("[1, 2, // c\n]", Indent.Minified));

    [Fact]
    public void FormatJson_StringContainingSpaces_NotReindented() =>
        Assert.Equal("{\"a\":\"    x\"}", DevTools.FormatJson("{\"a\":\"    x\"}", Indent.Minified));

    [Theory]
    [InlineData("{bad")]
    [InlineData("")]
    [InlineData("{\"a\":}")]
    public void FormatJson_Invalid_ThrowsFormatException(string s) =>
        Assert.Throws<FormatException>(() => DevTools.FormatJson(s));

    [Fact]
    public void SortJson_SortsKeysRecursively_KeepsArrayOrder() =>
        Assert.Equal("{\"a\":{\"x\":1,\"y\":2},\"b\":[3,1,2],\"c\":[{\"m\":1,\"z\":2}]}",
            DevTools.SortJson("{\"b\":[3,1,2],\"c\":[{\"z\":2,\"m\":1}],\"a\":{\"y\":2,\"x\":1}}", Indent.Minified));

    [Fact]
    public void SortJson_OrdinalOrder_UppercaseFirst() =>
        Assert.Equal("{\"B\":1,\"a\":2}", DevTools.SortJson("{\"a\":2,\"B\":1}", Indent.Minified));

    [Fact]
    public void SortJson_NullValuesSurvive() =>
        Assert.Equal("{\"a\":null,\"b\":1}", DevTools.SortJson("{\"b\":1,\"a\":null}", Indent.Minified));

    [Fact]
    public void SortJson_Invalid_Throws() => Assert.Throws<FormatException>(() => DevTools.SortJson("nope"));

    [Theory]
    [InlineData("{\"a\":1}", true)]
    [InlineData(" [1,2] ", true)]
    [InlineData("{bad", false)]
    [InlineData("hello", false)]
    [InlineData("123", false)]
    public void IsJson(string s, bool expected) => Assert.Equal(expected, DevTools.IsJson(s));
}

public class DevToolsYamlTests
{
    static string Y(string json) => DevTools.JsonToYaml(json).Replace("\r\n", "\n");

    [Fact]
    public void FlatObject() =>
        Assert.Equal("name: x\nn: 1\nok: true\nflag: false\nnone: null\npi: 1.5\n", Y("{\"name\":\"x\",\"n\":1,\"ok\":true,\"flag\":false,\"none\":null,\"pi\":1.5}"));

    [Fact]
    public void NestedObjectsAndArrays() =>
        Assert.Equal("list:\n  - 1\n  - 2\nobj:\n  a: b\n  deep:\n    k: v\n", Y("{\"list\":[1,2],\"obj\":{\"a\":\"b\",\"deep\":{\"k\":\"v\"}}}"));

    [Fact]
    public void ArrayOfObjects() =>
        Assert.Equal("items:\n  - a: 1\n    b: 2\n  - a: 3\n", Y("{\"items\":[{\"a\":1,\"b\":2},{\"a\":3}]}"));

    [Fact]
    public void TopLevelArray() => Assert.Equal("- 1\n- two\n", Y("[1,\"two\"]"));

    [Fact]
    public void NestedArrays()
    {
        var y = Y("[[1,2],[3]]");
        Assert.Contains("  - 1\n  - 2", y);
        Assert.Contains("  - 3", y);
    }

    [Fact]
    public void EmptyContainers() => Assert.Equal("a: {}\nb: []\n", Y("{\"a\":{},\"b\":[]}"));

    [Theory]
    [InlineData("true", "\"true\"")]
    [InlineData("Null", "\"Null\"")]
    [InlineData("yes", "\"yes\"")]
    [InlineData("", "\"\"")]
    [InlineData("123", "\"123\"")]
    [InlineData("a: b", "\"a: b\"")]
    [InlineData("# not a comment", "\"# not a comment\"")]
    [InlineData("- item", "\"- item\"")]
    [InlineData("say \\\"hi\\\"", "\"say \\\"hi\\\"\"")]
    [InlineData("line1\\nline2", "\"line1\\nline2\"")]
    [InlineData("back\\\\slash", "\"back\\\\slash\"")]
    [InlineData("trailing ", "\"trailing \"")]
    [InlineData("hello world", "hello world")]
    [InlineData("path/to-file.txt", "path/to-file.txt")]
    public void StringScalars(string jsonContent, string yaml) =>
        Assert.Equal("v: " + yaml + "\n", Y("{\"v\":\"" + jsonContent + "\"}"));

    [Fact]
    public void SpecialKeysAreQuoted() => Assert.Equal("\"a:b\": 1\nmy key: 2\n\"true\": 3\n", Y("{\"a:b\":1,\"my key\":2,\"true\":3}"));

    [Fact]
    public void TopLevelScalar() => Assert.Equal("5\n", Y("5"));

    [Fact]
    public void Invalid_Throws() => Assert.Throws<FormatException>(() => DevTools.JsonToYaml("{"));
}

public class DevToolsXmlTests
{
    static string N(string s) => s.Replace("\r\n", "\n");

    [Fact]
    public void FormatXml_TwoSpaces() =>
        Assert.Equal("<a>\n  <b>1</b>\n  <c />\n</a>", N(DevTools.FormatXml("<a><b>1</b><c/></a>")));

    [Fact]
    public void FormatXml_FourSpacesAndTab()
    {
        Assert.Equal("<a>\n    <b>1</b>\n</a>", N(DevTools.FormatXml("<a><b>1</b></a>", Indent.FourSpaces)));
        Assert.Equal("<a>\n\t<b>1</b>\n</a>", N(DevTools.FormatXml("<a><b>1</b></a>", Indent.Tab)));
    }

    [Fact]
    public void FormatXml_Minified() =>
        Assert.Equal("<a><b>1</b></a>", DevTools.FormatXml("<a>\n  <b>1</b>\n</a>", Indent.Minified));

    [Fact]
    public void FormatXml_KeepsDeclarationWhenPresent() =>
        Assert.StartsWith("<?xml version=\"1.0\"", DevTools.FormatXml("<?xml version=\"1.0\"?><a/>"));

    [Fact]
    public void FormatXml_OmitsDeclarationWhenAbsent() =>
        Assert.DoesNotContain("<?xml", DevTools.FormatXml("<a/>"));

    [Theory]
    [InlineData("<a>")]
    [InlineData("plain")]
    [InlineData("")]
    public void FormatXml_Invalid_Throws(string s) => Assert.Throws<FormatException>(() => DevTools.FormatXml(s));

    [Theory]
    [InlineData("<a/>", true)]
    [InlineData("<a><b></a>", false)]
    [InlineData("hi", false)]
    public void IsXml(string s, bool expected) => Assert.Equal(expected, DevTools.IsXml(s));
}

public class DevToolsEncodingTests
{
    [Fact]
    public void Base64_Encode() => Assert.Equal("aGVsbG8=", DevTools.Base64Encode("hello"));

    [Fact]
    public void Base64_RoundTrip_Unicode() => Assert.Equal("héllo 😀", DevTools.Base64Decode(DevTools.Base64Encode("héllo 😀")));

    [Fact]
    public void Base64_Decode_UrlSafeAndUnpadded()
    {
        Assert.Equal(">>>???", DevTools.Base64Decode("Pj4+Pz8/"));
        Assert.Equal(">>>???", DevTools.Base64Decode("Pj4-Pz8_"));
        Assert.Equal("hello", DevTools.Base64Decode("aGVsbG8"));
        Assert.Equal("hello", DevTools.Base64Decode("  aGVsbG8=\n"));
    }

    [Theory]
    [InlineData("!!!!")]
    [InlineData("a")]
    [InlineData("ab$d")]
    public void Base64_Decode_Invalid_Throws(string s) => Assert.Throws<FormatException>(() => DevTools.Base64Decode(s));

    [Theory]
    [InlineData("aGVsbG8=", true)]
    [InlineData("aGVsbG8", false)]
    [InlineData("abc", false)]
    [InlineData("hello world!", false)]
    public void IsBase64(string s, bool expected) => Assert.Equal(expected, DevTools.IsBase64(s));

    [Theory]
    [InlineData("a\\nb", "a\nb")]
    [InlineData("a\\tb\\r", "a\tb\r")]
    [InlineData("q\\\"q", "q\"q")]
    [InlineData("back\\\\slash", "back\\slash")]
    [InlineData("\\u0041\\u00e9", "Aé")]
    [InlineData("x\\u0041", "xA")]
    [InlineData("\\ud83d\\ude00", "😀")]
    [InlineData("a\\/b", "a/b")]
    [InlineData("\\q", "\\q")]
    [InlineData("end\\", "end\\")]
    [InlineData("\\u12", "\\u12")]
    public void Unescape(string input, string expected) => Assert.Equal(expected, DevTools.Unescape(input));

    [Theory]
    [InlineData("a\nb", "a\\nb")]
    [InlineData("a\tb", "a\\tb")]
    [InlineData("say \"hi\"", "say \\\"hi\\\"")]
    [InlineData("back\\slash", "back\\\\slash")]
    [InlineData("é<>", "é<>")]
    public void Escape(string input, string expected) => Assert.Equal(expected, DevTools.Escape(input));

    [Fact]
    public void EscapeUnescape_RoundTrip()
    {
        const string s = "line1\nline2\t\"quoted\" \\ end";
        Assert.Equal(s, DevTools.Unescape(DevTools.Escape(s)));
    }

    [Theory]
    [InlineData("a\\nb", true)]
    [InlineData("\\u0041", true)]
    [InlineData("plain", false)]
    [InlineData("C:\\x", false)]
    public void HasEscapes(string s, bool expected) => Assert.Equal(expected, DevTools.HasEscapes(s));

    [Fact]
    public void UrlEncodeDecode()
    {
        Assert.Equal("a%20b%26c%3Dd%2F", DevTools.UrlEncode("a b&c=d/"));
        Assert.Equal("a b&c", DevTools.UrlDecode("a%20b%26c"));
        Assert.Equal("a b c", DevTools.UrlDecode("a+b%20c"));
        Assert.Equal("é", DevTools.UrlDecode(DevTools.UrlEncode("é")));
    }

    [Fact]
    public void HtmlEncodeDecode()
    {
        Assert.Equal("&lt;a href=&quot;x&quot;&gt;&amp;&lt;/a&gt;", DevTools.HtmlEncode("<a href=\"x\">&</a>"));
        Assert.Equal("<b>&", DevTools.HtmlDecode("&lt;b&gt;&amp;"));
    }
}

public class DevToolsHashTests
{
    [Theory]
    [InlineData("MD5", "abc", "900150983cd24fb0d6963f7d28e17f72")]
    [InlineData("SHA1", "abc", "a9993e364706816aba3e25717850c26c9cd0d89d")]
    [InlineData("SHA256", "abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("sha256", "", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [InlineData("SHA512", "abc", "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f")]
    [InlineData("MD5", "", "d41d8cd98f00b204e9800998ecf8427e")]
    public void KnownVectors(string alg, string input, string expected) => Assert.Equal(expected, DevTools.Hash(input, alg));

    [Fact]
    public void UnknownAlgorithm_Throws() => Assert.Throws<ArgumentException>(() => DevTools.Hash("x", "CRC32"));

    [Fact]
    public void NewGuid_IsValidAndUnique()
    {
        var a = DevTools.NewGuid(); var b = DevTools.NewGuid();
        Assert.True(Guid.TryParse(a, out _));
        Assert.NotEqual(a, b);
    }
}

public class DevToolsTimestampTests
{
    [Fact]
    public void Epoch_Seconds() => Assert.StartsWith("UTC:   1970-01-01 00:00:00\nLocal: ", DevTools.Timestamp("0"));

    [Fact]
    public void Seconds_KnownValue() => Assert.Contains("UTC:   2023-11-14 22:13:20", DevTools.Timestamp("1700000000"));

    [Fact]
    public void Milliseconds_AreDetected() => Assert.Contains("UTC:   2023-11-14 22:13:20", DevTools.Timestamp("1700000000000"));

    [Fact]
    public void DateToUnixSeconds() => Assert.Equal("1700000000", DevTools.Timestamp("2023-11-14T22:13:20Z"));

    [Fact]
    public void LocalLine_HasOffset() => Assert.Matches(@"Local: \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} [+-]\d{2}:\d{2}", DevTools.Timestamp("1700000000"));

    [Theory]
    [InlineData("hello")]
    [InlineData("")]
    public void Invalid_Throws(string s) => Assert.Throws<FormatException>(() => DevTools.Timestamp(s));
}
