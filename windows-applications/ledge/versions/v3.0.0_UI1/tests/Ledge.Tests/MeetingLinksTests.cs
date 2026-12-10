using Ledge.Core;

namespace Ledge.Tests;

public class MeetingLinksTests
{
    [Theory]
    [InlineData("Join: https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc/0?context=x ok", "https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc/0?context=x", "Teams")]
    [InlineData("https://teams.live.com/meet/9876543210?p=abc", "https://teams.live.com/meet/9876543210?p=abc", "Teams")]
    [InlineData("see https://zoom.us/j/123456789?pwd=abc", "https://zoom.us/j/123456789?pwd=abc", "Zoom")]
    [InlineData("see https://acme-corp.zoom.us/j/123456789", "https://acme-corp.zoom.us/j/123456789", "Zoom")]
    [InlineData("https://us02web.zoom.us/w/123", "https://us02web.zoom.us/w/123", "Zoom")]
    [InlineData("https://meet.google.com/abc-defg-hij", "https://meet.google.com/abc-defg-hij", "Google Meet")]
    [InlineData("https://acme.webex.com/meet/jdoe", "https://acme.webex.com/meet/jdoe", "Webex")]
    public void FindsLinkAndService(string text, string url, string service)
    {
        var found = MeetingLinks.Find(text);
        Assert.Equal(url, found);
        Assert.Equal(service, MeetingLinks.Service(found!));
    }

    [Theory]
    [InlineData("no link here")]
    [InlineData("https://example.com/page")]
    [InlineData("http://zoom.us/j/123")]
    [InlineData("")]
    public void NoLink_ReturnsNull(string text) => Assert.Null(MeetingLinks.Find(text));

    [Fact] public void NullText_ReturnsNull() => Assert.Null(MeetingLinks.Find(null));

    [Fact] public void TrailingPunctuationTrimmed() =>
        Assert.Equal("https://meet.google.com/abc-defg-hij", MeetingLinks.Find("Join at https://meet.google.com/abc-defg-hij."));

    [Fact] public void StopsAtAngleBracket() =>
        Assert.Equal("https://meet.google.com/abc", MeetingLinks.Find("<https://meet.google.com/abc>"));

    [Fact] public void CaseInsensitive() =>
        Assert.NotNull(MeetingLinks.Find("HTTPS://MEET.GOOGLE.COM/abc"));

    [Fact] public void FirstLinkWins() =>
        Assert.Contains("zoom", MeetingLinks.Find("https://zoom.us/j/1 and https://meet.google.com/x"));

    [Fact] public void Service_Unknown() => Assert.Equal("meeting", MeetingLinks.Service("https://example.com"));

    [Fact] public void CalendarEvent_JoinUrl_FromDescription()
    {
        var e = new CalendarEvent { Description = "Agenda\nhttps://zoom.us/j/555 thanks" };
        Assert.Equal("https://zoom.us/j/555", e.JoinUrl);
    }

    [Fact] public void CalendarEvent_JoinUrl_FromLocation() =>
        Assert.Equal("https://meet.google.com/a-b", new CalendarEvent { Location = "https://meet.google.com/a-b" }.JoinUrl);

    [Fact] public void CalendarEvent_JoinUrl_FromUrlField() =>
        Assert.Equal("https://acme.webex.com/meet/x", new CalendarEvent { Url = "https://acme.webex.com/meet/x" }.JoinUrl);

    [Fact] public void CalendarEvent_JoinUrl_None() => Assert.Null(new CalendarEvent { Description = "lunch" }.JoinUrl);
}
