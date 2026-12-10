using Ledge.Core;
using static Ledge.Core.SelectionInsight;

namespace Ledge.Tests;

public class SelectionInsightTests
{
    [Fact] public void Url()
    {
        var i = Analyze("https://example.com/path");
        Assert.Equal(Kind.Url, i.Kind);
        Assert.Equal("Link", i.BarText);
    }

    [Fact] public void Empty_IsTextNull() => Assert.Equal(new Insight(Kind.Text, null), Analyze("   "));

    [Fact] public void Quantity_KmToMiles()
    {
        var i = Analyze("5 km");
        Assert.Equal(Kind.Quantity, i.Kind);
        Assert.Contains("mi", i.BarText);
        Assert.StartsWith("3.1", i.BarText);
    }

    [Fact] public void Money_NoRate_ShowsPair()
    {
        var i = Analyze("100 usd");
        Assert.Equal(Kind.Money, i.Kind);
        Assert.Equal("USD → EUR", i.BarText);
    }

    [Fact] public void Money_WithRate_ShowsConverted()
    {
        string? asked = null;
        var i = Analyze("100 usd", k => { asked = k; return 0.9; });
        Assert.Equal("usd>eur", asked);
        Assert.Equal("90.00 EUR", i.BarText);
    }

    [Fact] public void Money_RateReturnsNull_FallsBackToPair() =>
        Assert.Equal("USD → EUR", Analyze("100 usd", _ => null).BarText);

    [Fact] public void Money_FavoriteCurrencies_ChooseTarget()
    {
        var i = Analyze("100 usd", null, new[] { "usd", "gbp" });
        Assert.Equal("USD → GBP", i.BarText);
    }

    [Fact] public void Money_TargetDiffersFromSource_WhenFavoriteIsSame() =>
        Assert.Equal("EUR → USD", Analyze("50 eur").BarText);

    [Fact] public void Color_Hex()
    {
        var i = Analyze("#ff0000");
        Assert.Equal(Kind.Color, i.Kind);
        Assert.Contains("FF0000", i.BarText!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact] public void Color_Rgb() => Assert.Equal(Kind.Color, Analyze("rgb(10, 20, 30)").Kind);

    [Fact] public void Json()
    {
        var i = Analyze("{\"a\": 1, \"b\": [1,2]}");
        Assert.Equal(Kind.Json, i.Kind);
        Assert.Equal("JSON", i.BarText);
    }

    [Fact] public void Xml()
    {
        var i = Analyze("<root><a>1</a></root>");
        Assert.Equal(Kind.Xml, i.Kind);
        Assert.Equal("XML", i.BarText);
    }

    [Fact] public void Base64()
    {
        var i = Analyze("SGVsbG8gV29ybGQh");
        Assert.Equal(Kind.Base64, i.Kind);
        Assert.Equal("Base64", i.BarText);
    }

    [Fact] public void Escaped()
    {
        var i = Analyze("hello\\nworld and more");
        Assert.Equal(Kind.Escaped, i.Kind);
        Assert.Equal("Escaped text", i.BarText);
    }

    [Fact] public void PlainText_WordCount()
    {
        var i = Analyze("the quick brown fox jumps");
        Assert.Equal(Kind.Text, i.Kind);
        Assert.Equal("5 words", i.BarText);
    }

    [Fact] public void SingleWord_NullBarText()
    {
        var i = Analyze("hello");
        Assert.Equal(Kind.Text, i.Kind);
        Assert.Null(i.BarText);
    }

    [Fact] public void Text_IsTrimmed() => Assert.Equal("2 words", Analyze("  two words \n").BarText);

    [Fact] public void LongNonUnitText_FallsThroughToWordCount() =>
        Assert.Equal("13 words", Analyze("this is a rather long sentence that has exactly twelve words in it").BarText);
}
