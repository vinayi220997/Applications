using System.Globalization;
using Ledge.Core;

namespace Ledge.Tests;

public class TextToolsTests
{
    public TextToolsTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    [Theory]
    [InlineData("UPPERCASE", "Hello World", "HELLO WORLD")]
    [InlineData("lowercase", "Hello World", "hello world")]
    [InlineData("Title Case", "hello wORLD of tests", "Hello World Of Tests")]
    [InlineData("Sentence case", "hello world. how ARE you? fine", "Hello world. How are you? Fine")]
    [InlineData("Sentence case", "first\nsecond line", "First\nSecond line")]
    [InlineData("Trim lines", "  a  \n b \r\n\tc", "a\nb\nc")]
    [InlineData("Join lines", "a\n b \n\nc", "a b c")]
    [InlineData("Remove empty lines", "a\n\n  \nb\n", "a\nb")]
    [InlineData("Sort lines", "b\nitem10\nitem2\na", "a\nb\nitem2\nitem10")]
    [InlineData("Remove duplicate lines", "a\nb\na\nc\nb", "a\nb\nc")]
    [InlineData("Reverse", "abc", "cba")]
    [InlineData("Slug", "Héllo, Wörld! 2024", "hello-world-2024")]
    [InlineData("Slug", "  --Hi There--  ", "hi-there")]
    public void Apply(string action, string input, string expected) => Assert.Equal(expected, TextTools.Apply(action, input));

    [Fact]
    public void EveryListedAction_IsSupported()
    {
        foreach (var a in TextTools.Actions)
            TextTools.Apply(a, "Some text\nmore text");
        Assert.Equal(11, TextTools.Actions.Length);
    }

    [Fact]
    public void UnknownAction_Throws() => Assert.Throws<ArgumentException>(() => TextTools.Apply("Nope", "x"));

    [Fact]
    public void Count_Basic()
    {
        var s = TextTools.Count("Hello world\nfoo");
        Assert.Equal(15, s.Characters);
        Assert.Equal(13, s.CharactersNoSpaces);
        Assert.Equal(3, s.Words);
        Assert.Equal(2, s.Lines);
    }

    [Fact]
    public void Count_Empty()
    {
        var s = TextTools.Count("");
        Assert.Equal(0, s.Characters); Assert.Equal(0, s.Words); Assert.Equal(0, s.Lines);
        Assert.Equal(TimeSpan.Zero, s.ReadingTime);
    }

    [Fact]
    public void Count_ApostrophesAndHyphens() => Assert.Equal(3, TextTools.Count("don't stop well-known").Words);

    [Fact]
    public void Count_ReadingTime_230WordsIsOneMinute()
    {
        var s = TextTools.Count(string.Join(" ", Enumerable.Repeat("word", 230)));
        Assert.Equal(230, s.Words);
        Assert.Equal(TimeSpan.FromMinutes(1), s.ReadingTime);
    }

    [Fact]
    public void Count_CrLfLines() => Assert.Equal(3, TextTools.Count("a\r\nb\r\nc").Lines);
}
