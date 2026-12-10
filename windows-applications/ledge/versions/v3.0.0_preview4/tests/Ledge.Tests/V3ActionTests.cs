using Ledge.Core;

namespace Ledge.Tests;

/// <summary>3.0 (A5/W): "Copy clean link" removes only tracking parts.</summary>
public class V3ActionTests
{
    [Theory]
    [InlineData("https://a.com/x?utm_source=n&utm_medium=e", "https://a.com/x")]
    [InlineData("https://a.com/x?id=5&fbclid=abc&b=2#top", "https://a.com/x?id=5&b=2#top")]
    [InlineData("https://a.com/x?id=5", "https://a.com/x?id=5")]
    [InlineData("https://a.com/x", "https://a.com/x")]
    [InlineData("not a link?utm_source=x", "not a link?utm_source=x")]
    [InlineData("ftp://a.com/f?utm_source=x", "ftp://a.com/f?utm_source=x")]
    [InlineData("  https://a.com/?GCLID=1  ", "https://a.com/")]
    public void Cleans_tracking_only(string input, string expected) => Assert.Equal(expected, LinkCleaner.Clean(input));
}
