using System.Net;
using Ledge.Core;

namespace Ledge.Tests;

public class CalendarFeedServiceTests : TempDirTest
{
    const string Ics = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:1\r\nSUMMARY:Planning\r\nDTSTART:20260305T090000\r\nDTEND:20260305T100000\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
    static readonly DateTime From = new(2026, 3, 1), To = new(2026, 4, 1);

    (CalendarFeedService svc, FakeHandler h) Make(Func<HttpRequestMessage, HttpResponseMessage> f)
    {
        var h = new FakeHandler(f);
        return (new CalendarFeedService(new HttpClient(h), P("cache")), h);
    }

    [Theory]
    [InlineData("webcal://example.com/a.ics", "https://example.com/a.ics")]
    [InlineData("WEBCAL://example.com/a.ics", "https://example.com/a.ics")]
    [InlineData("  https://example.com/a.ics  ", "https://example.com/a.ics")]
    [InlineData("http://example.com/a.ics", "http://example.com/a.ics")]
    public void Normalize(string input, string expected) => Assert.Equal(expected, CalendarFeedService.Normalize(input));

    [Fact] public async Task Success_ReturnsEventsAndCaches()
    {
        var (svc, h) = Make(_ => FakeHandler.Text(Ics));
        var (events, errors) = await svc.LoadAsync(new[] { "https://example.com/a.ics" }, From, To);
        Assert.Equal("Planning", Assert.Single(events).Summary);
        Assert.Empty(errors);
        Assert.Single(Directory.GetFiles(P("cache"), "*.ics"));
    }

    [Fact] public async Task Webcal_RequestedOverHttps()
    {
        var (svc, h) = Make(_ => FakeHandler.Text(Ics));
        await svc.LoadAsync(new[] { "webcal://example.com/a.ics" }, From, To);
        Assert.Equal("https://example.com/a.ics", h.Requests[0].RequestUri!.ToString());
    }

    [Fact] public async Task Failure_FallsBackToCache_AndReportsError()
    {
        var fail = false;
        var (svc, _) = Make(_ => fail ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : FakeHandler.Text(Ics));
        await svc.LoadAsync(new[] { "https://example.com/a.ics" }, From, To);
        fail = true;
        var (events, errors) = await svc.LoadAsync(new[] { "https://example.com/a.ics" }, From, To);
        Assert.Single(events);
        var err = Assert.Single(errors);
        Assert.StartsWith("example.com:", err);
    }

    [Fact] public async Task Failure_NoCache_EmptyWithError()
    {
        var (svc, _) = Make(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var (events, errors) = await svc.LoadAsync(new[] { "https://example.com/a.ics" }, From, To);
        Assert.Empty(events);
        Assert.Single(errors);
    }

    [Fact] public async Task NetworkException_ReportedNotThrown()
    {
        var (svc, _) = Make(_ => throw new HttpRequestException("boom"));
        var (events, errors) = await svc.LoadAsync(new[] { "https://example.com/a.ics" }, From, To);
        Assert.Empty(events);
        Assert.Contains("boom", Assert.Single(errors));
    }

    [Fact] public async Task NonIcsContent_IsError_AndNotCached()
    {
        var (svc, _) = Make(_ => FakeHandler.Text("<html>login</html>"));
        var (events, errors) = await svc.LoadAsync(new[] { "https://example.com/a.ics" }, From, To);
        Assert.Empty(events);
        Assert.Contains("not an iCalendar feed", Assert.Single(errors));
        Assert.Empty(Directory.GetFiles(P("cache")));
    }

    [Fact] public async Task NonIcs_DoesNotReplaceGoodCache()
    {
        var bad = false;
        var (svc, _) = Make(_ => FakeHandler.Text(bad ? "nope" : Ics));
        await svc.LoadAsync(new[] { "https://example.com/a.ics" }, From, To);
        bad = true;
        var (events, errors) = await svc.LoadAsync(new[] { "https://example.com/a.ics" }, From, To);
        Assert.Single(events);
        Assert.Single(errors);
    }

    [Fact] public async Task MultipleFeeds_Merged_OneFailureDoesNotBlockOthers()
    {
        var ics2 = Ics.Replace("Planning", "Retro").Replace("20260305T09", "20260304T09").Replace("20260305T10", "20260304T10");
        var (svc, _) = Make(r => r.RequestUri!.Host switch
        {
            "a.example" => FakeHandler.Text(Ics),
            "b.example" => FakeHandler.Text(ics2),
            _ => new HttpResponseMessage(HttpStatusCode.Forbidden),
        });
        var (events, errors) = await svc.LoadAsync(new[] { "https://a.example/x.ics", "https://c.example/x.ics", "https://b.example/x.ics" }, From, To);
        Assert.Equal(new[] { "Retro", "Planning" }, events.Select(e => e.Summary));
        Assert.Single(errors);
        Assert.StartsWith("c.example", errors[0]);
    }

    [Fact] public async Task WindowApplied()
    {
        var (svc, _) = Make(_ => FakeHandler.Text(Ics));
        var (events, _) = await svc.LoadAsync(new[] { "https://example.com/a.ics" }, new DateTime(2026, 6, 1), new DateTime(2026, 7, 1));
        Assert.Empty(events);
    }

    [Fact] public async Task NoFeeds_Empty()
    {
        var (svc, h) = Make(_ => FakeHandler.Text(Ics));
        var (events, errors) = await svc.LoadAsync(Array.Empty<string>(), From, To);
        Assert.Empty(events); Assert.Empty(errors); Assert.Empty(h.Requests);
    }

    [Fact] public async Task Cancellation_Propagates()
    {
        var (svc, _) = Make(_ => FakeHandler.Text(Ics));
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => svc.LoadAsync(new[] { "https://example.com/a.ics" }, From, To, cts.Token));
    }
}
