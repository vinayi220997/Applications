using System.Net;
using Ledge.Core;

namespace Ledge.Tests;

public class CurrencyParseTests
{
    [Fact]
    public void Dollar_Prefix()
    {
        var q = CurrencyService.Parse("$25")!;
        Assert.Equal(25, q.Amount); Assert.Equal("usd", q.From); Assert.Null(q.To);
    }

    [Fact]
    public void CodeSuffix()
    {
        var q = CurrencyService.Parse("100 usd")!;
        Assert.Equal(100, q.Amount); Assert.Equal("usd", q.From);
    }

    [Fact]
    public void SymbolWithTarget()
    {
        var q = CurrencyService.Parse("€3.50 to inr")!;
        Assert.Equal(3.5, q.Amount); Assert.Equal("eur", q.From); Assert.Equal("inr", q.To);
    }

    [Fact]
    public void ThousandsSeparator()
    {
        var q = CurrencyService.Parse("1,000 JPY")!;
        Assert.Equal(1000, q.Amount); Assert.Equal("jpy", q.From);
    }

    [Theory]
    [InlineData("£10", "gbp")]
    [InlineData("¥500", "jpy")]
    [InlineData("₹99", "inr")]
    [InlineData("R$5", "brl")]
    [InlineData("5 EUR", "eur")]
    [InlineData("5 XYZ", "xyz")]
    public void Codes(string text, string code) => Assert.Equal(code, CurrencyService.Parse(text)!.From);

    [Fact]
    public void TargetIsLowercased() => Assert.Equal("eur", CurrencyService.Parse("100 usd to EUR")!.To);

    [Fact]
    public void FractionalWithTarget()
    {
        var q = CurrencyService.Parse("1,000.50 eur in usd")!;
        Assert.Equal(1000.5, q.Amount); Assert.Equal("usd", q.To);
    }

    [Theory]
    [InlineData("")]
    [InlineData("25")]
    [InlineData("hello")]
    [InlineData("5 xyz1")]
    [InlineData("5 abc")]   // lowercase unknown code
    public void Invalid(string text) => Assert.Null(CurrencyService.Parse(text));
}

public class CurrencyServiceTests : TempDirTest
{
    const string Json = "{\"date\":\"2026-12-01\",\"usd\":{\"eur\":0.9,\"inr\":83.5,\"jpy\":150,\"note\":\"x\"}}";
    readonly FakeClock _clock = new();

    CurrencyService Svc(FakeHandler h) => new(new HttpClient(h), P("rates"), _clock);
    static FakeHandler Ok() => new(_ => FakeHandler.Text(Json));

    [Fact]
    public async Task ParsesRates()
    {
        var t = await Svc(Ok()).GetRatesAsync("usd");
        Assert.Equal("usd", t.Base);
        Assert.Equal("2026-12-01", t.Date);
        Assert.Equal(0.9, t.Rates["eur"]);
        Assert.Equal(83.5, t.Rates["inr"]);
        Assert.False(t.Rates.ContainsKey("note"));
        Assert.Equal(_clock.Now, t.Fetched);
    }

    [Fact]
    public async Task BaseCodeIsCaseInsensitive_AndUsesFirstUrl()
    {
        var h = Ok();
        await Svc(h).GetRatesAsync("USD");
        Assert.Single(h.Requests);
        Assert.Contains("cdn.jsdelivr.net", h.Requests[0].RequestUri!.ToString());
        Assert.EndsWith("/usd.min.json", h.Requests[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task CachedWithin24h_NoSecondRequest()
    {
        var h = Ok();
        var s = Svc(h);
        await s.GetRatesAsync("usd");
        _clock.Advance(TimeSpan.FromHours(23));
        var t = await s.GetRatesAsync("usd");
        Assert.Single(h.Requests);
        Assert.Equal(0.9, t.Rates["eur"]);
    }

    [Fact]
    public async Task CacheSurvivesNewServiceInstance()
    {
        var h = Ok();
        await Svc(h).GetRatesAsync("usd");
        await Svc(h).GetRatesAsync("usd");
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task ExpiredCache_Refetches()
    {
        var h = Ok();
        var s = Svc(h);
        await s.GetRatesAsync("usd");
        _clock.Advance(TimeSpan.FromHours(25));
        await s.GetRatesAsync("usd");
        Assert.Equal(2, h.Requests.Count);
    }

    [Fact]
    public async Task FallbackUrl_UsedWhenFirstFails()
    {
        var h = new FakeHandler(r => r.RequestUri!.Host.Contains("jsdelivr")
            ? FakeHandler.Text("boom", HttpStatusCode.InternalServerError) : FakeHandler.Text(Json));
        var t = await Svc(h).GetRatesAsync("usd");
        Assert.Equal(0.9, t.Rates["eur"]);
        Assert.Contains(h.Requests, r => r.RequestUri!.Host == "latest.currency-api.pages.dev");
    }

    [Fact]
    public async Task StaleCache_UsedWhenOffline()
    {
        var ok = Ok();
        await Svc(ok).GetRatesAsync("usd");
        _clock.Advance(TimeSpan.FromDays(3));
        var down = new FakeHandler(_ => throw new HttpRequestException("offline"));
        var t = await Svc(down).GetRatesAsync("usd");
        Assert.Equal(0.9, t.Rates["eur"]);
        Assert.True(down.Requests.Count >= 2);
    }

    [Fact]
    public async Task NoCacheAndOffline_Throws()
    {
        var down = new FakeHandler(_ => throw new HttpRequestException("offline"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Svc(down).GetRatesAsync("usd"));
    }

    [Fact]
    public async Task Convert_MultipliesByRate()
    {
        Assert.Equal(90, await Svc(Ok()).ConvertAsync(100, "usd", "EUR"), 6);
    }

    [Fact]
    public async Task Convert_SameCurrency_NoRequest()
    {
        var h = Ok();
        Assert.Equal(5, await Svc(h).ConvertAsync(5, "usd", "USD"));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Convert_UnknownTarget_Throws() =>
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Svc(Ok()).ConvertAsync(1, "usd", "zzz"));

    [Fact]
    public async Task Cached_ReturnsNullThenTable()
    {
        var s = Svc(Ok());
        Assert.Null(s.Cached("usd"));
        await s.GetRatesAsync("usd");
        Assert.Equal(150, s.Cached("usd")!.Rates["jpy"]);
    }
}
