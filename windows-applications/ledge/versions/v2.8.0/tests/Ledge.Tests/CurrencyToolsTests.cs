using System.Net;
using Ledge.Core;

namespace Ledge.Tests;

public class CurrencyToolsTests : TempDirTest
{
    [Theory]
    [InlineData("1", 1)]
    [InlineData("1,250.50", 1250.5)]
    [InlineData("1 250", 1250)]
    [InlineData("12,5", 12.5)]
    [InlineData("2.5k", 2500)]
    [InlineData("3M", 3_000_000)]
    [InlineData("1.2b", 1_200_000_000)]
    [InlineData("100+25", 125)]
    [InlineData("12*3.5", 42)]
    [InlineData("(10+5)/3", 5)]
    [InlineData("1,000,000", 1_000_000)]
    [InlineData("0", 0)]
    [InlineData("100 − 40", 60)]
    public void Amounts_are_read(string text, double expected) => Assert.Equal(expected, CurrencyAmount.Parse(text, out _)!.Value, 6);

    [Theory]
    [InlineData("", "Enter an amount.")]
    [InlineData("abc", "isn't an amount")]
    [InlineData("5/0", "division by zero")]
    [InlineData("10-20", "zero or more")]
    [InlineData("(5+2", "isn't an amount")]
    [InlineData("1e20", "isn't an amount")]
    public void Bad_amounts_say_why(string text, string reason)
    {
        Assert.Null(CurrencyAmount.Parse(text, out var err));
        Assert.Contains(reason, err);
    }

    [Theory]
    [InlineData(1234.5, "usd", "1,234.50")]
    [InlineData(1234.5, "jpy", "1,235")]
    [InlineData(1.23456, "kwd", "1.235")]
    [InlineData(0.00012345, "btc", "0.00012345")]
    [InlineData(0.000123, "usd", "0.000123")]
    public void Numbers_use_the_currencys_decimals(double v, string code, string expected) => Assert.Equal(expected, CurrencyFormat.Number(v, code));

    [Fact]
    public void Rates_keep_significant_digits()
    {
        Assert.Equal("93.0389", CurrencyFormat.Rate(93.03886865));
        Assert.Equal("0.010748", CurrencyFormat.Rate(0.0107481));
        Assert.Equal("just now", CurrencyFormat.Age(TimeSpan.FromSeconds(30)));
        Assert.Equal("3 hours ago", CurrencyFormat.Age(TimeSpan.FromHours(3.2)));
        Assert.Equal("4 days ago", CurrencyFormat.Age(TimeSpan.FromDays(4)));
    }

    [Fact]
    public void History_moves_repeats_to_the_top_and_keeps_a_limit()
    {
        var h = new CurrencyHistory(P("h.json"));
        for (var i = 0; i < 8; i++) h.Add(new CurrencyHistoryEntry { Amount = i, From = "usd", To = "inr", Result = i * 93 }, 5);
        Assert.Equal(5, h.Items.Count);
        h.Add(new CurrencyHistoryEntry { Amount = 5, From = "usd", To = "inr" }, 5);
        Assert.Equal(5, h.Items.Count);
        Assert.Equal(5, h.Items[0].Amount);
        var again = new CurrencyHistory(P("h.json"));
        Assert.Equal(5, again.Items.Count);
        again.Clear();
        Assert.Empty(new CurrencyHistory(P("h.json")).Items);
    }

    static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public async Task Real_rate_file_of_5_December_2026_converts()
    {
        var clock = new FakeClock();
        var svc = new CurrencyService(new HttpClient(new FakeHandler(_ => FakeHandler.Text(Fixture("usd-2026-12-05.min.json")))), P("rates"), clock);
        var t = await svc.GetRatesAsync("usd");
        Assert.Equal("2026-12-05", t.Date);
        Assert.True(t.Rates.Count > 300);
        Assert.Equal(93.03886865, t.Rates["inr"], 6);
        Assert.Equal(9303.886865, await svc.ConvertAsync(100, "usd", "inr"), 4);
    }

    [Fact]
    public async Task Refresh_goes_to_the_internet_and_offline_falls_back_to_saved_rates()
    {
        var clock = new FakeClock();
        var calls = 0; var down = false;
        var svc = new CurrencyService(new HttpClient(new FakeHandler(_ => { calls++; if (down) throw new HttpRequestException("offline"); return FakeHandler.Text(Fixture("usd-2026-12-05.min.json")); })), P("rates"), clock);
        await svc.GetRatesAsync("usd");
        var first = calls;
        await svc.GetRatesAsync("usd");
        Assert.Equal(first, calls);                 // saved, less than a day old
        await svc.GetRatesAsync("usd", force: true);
        Assert.True(calls > first);                 // refresh asked the internet
        Assert.False(svc.LastWasOffline);
        down = true;
        var t = await svc.GetRatesAsync("usd", force: true);
        Assert.True(svc.LastWasOffline);
        Assert.Equal("2026-12-05", t.Date);
    }

    [Fact]
    public async Task Currency_names_are_fetched_saved_and_have_an_offline_fallback()
    {
        var svc = new CurrencyService(new HttpClient(new FakeHandler(_ => FakeHandler.Text(Fixture("currencies-2026-12-05.min.json")))), P("rates"), new FakeClock { Now = DateTime.Now });
        var names = await svc.GetNamesAsync();
        Assert.True(names.Count > 300);
        Assert.Equal("Indian Rupee", names["inr"]);
        var offline = new CurrencyService(new HttpClient(new FakeHandler(_ => throw new HttpRequestException("x"))), P("other"), new FakeClock());
        var fallback = await offline.GetNamesAsync();
        Assert.Equal("Euro", fallback["eur"]);
    }
}
