using Ledge.Core;

namespace Ledge.Tests;

public class IcsParserTests
{
    static readonly DateTime From = new(2020, 1, 1), To = new(2035, 1, 1);

    static string Cal(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\n" + string.Join("", events.Select(e => "BEGIN:VEVENT\r\n" + e.Replace("\n", "\r\n") + "\r\nEND:VEVENT\r\n")) + "END:VCALENDAR\r\n";

    static IReadOnlyList<CalendarEvent> Parse(string body, DateTime? from = null, DateTime? to = null) =>
        IcsParser.Parse(Cal(body), from ?? From, to ?? To);

    [Fact] public void UtcEvent()
    {
        var e = Assert.Single(Parse("UID:1\nSUMMARY:Standup\nDTSTART:20260310T100000Z\nDTEND:20260310T103000Z"));
        var exp = DateTime.SpecifyKind(new DateTime(2026, 3, 10, 10, 0, 0), DateTimeKind.Utc).ToLocalTime();
        Assert.Equal(exp, e.Start);
        Assert.Equal(TimeSpan.FromMinutes(30), e.End - e.Start);
        Assert.Equal("Standup", e.Summary);
        Assert.Equal("1", e.Uid);
        Assert.False(e.AllDay);
    }

    [Fact] public void TzidEvent_ConvertedToLocal()
    {
        var e = Assert.Single(Parse("SUMMARY:x\nDTSTART;TZID=Europe/London:20260115T100000\nDTEND;TZID=Europe/London:20260115T110000"));
        var london = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
        var exp = TimeZoneInfo.ConvertTime(new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Unspecified), london, TimeZoneInfo.Local);
        Assert.Equal(exp, e.Start);
        Assert.Equal(TimeSpan.FromHours(1), e.End - e.Start);
    }

    [Fact] public void TzidSummerTime_UsesDst()
    {
        var e = Assert.Single(Parse("SUMMARY:x\nDTSTART;TZID=Europe/London:20260715T100000\nDTEND;TZID=Europe/London:20260715T110000"));
        var utc = e.Start.Kind == DateTimeKind.Utc ? e.Start : TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(e.Start, DateTimeKind.Unspecified), TimeZoneInfo.Local);
        Assert.Equal(new DateTime(2026, 7, 15, 9, 0, 0), utc);
    }

    [Fact] public void QuotedTzid() =>
        Assert.Single(Parse("SUMMARY:x\nDTSTART;TZID=\"Europe/London\":20260115T100000\nDTEND;TZID=\"Europe/London\":20260115T110000"));

    [Fact] public void UnknownTzid_TreatedAsFloating()
    {
        var e = Assert.Single(Parse("SUMMARY:x\nDTSTART;TZID=Nowhere/Land:20260115T100000\nDTEND;TZID=Nowhere/Land:20260115T110000"));
        Assert.Equal(new DateTime(2026, 1, 15, 10, 0, 0), e.Start);
    }

    [Fact] public void FloatingTime()
    {
        var e = Assert.Single(Parse("SUMMARY:x\nDTSTART:20260115T100000\nDTEND:20260115T113000"));
        Assert.Equal(new DateTime(2026, 1, 15, 10, 0, 0), e.Start);
        Assert.Equal(new DateTime(2026, 1, 15, 11, 30, 0), e.End);
    }

    [Fact] public void AllDay_ValueDate()
    {
        var e = Assert.Single(Parse("SUMMARY:Holiday\nDTSTART;VALUE=DATE:20260305\nDTEND;VALUE=DATE:20260306"));
        Assert.True(e.AllDay);
        Assert.Equal(new DateTime(2026, 3, 5), e.Start);
        Assert.Equal(new DateTime(2026, 3, 6), e.End);
    }

    [Fact] public void AllDay_NoDtEnd_DefaultsToOneDay()
    {
        var e = Assert.Single(Parse("SUMMARY:x\nDTSTART;VALUE=DATE:20260305"));
        Assert.Equal(TimeSpan.FromHours(24), e.End - e.Start);
    }

    [Fact] public void NoDtEnd_DefaultsToOneHour()
    {
        var e = Assert.Single(Parse("SUMMARY:x\nDTSTART:20260305T090000"));
        Assert.Equal(TimeSpan.FromHours(1), e.End - e.Start);
    }

    [Fact] public void FoldedLines_Unfolded()
    {
        var e = Assert.Single(Parse("SUMMARY:Hel\n lo wor\n\tld\nDTSTART:20260305T090000"));
        Assert.Equal("Hello world", e.Summary);
    }

    [Fact] public void EscapedText()
    {
        var e = Assert.Single(Parse("SUMMARY:A\\, B\\; C\nDESCRIPTION:line1\\nline2\\Nline3 back\\\\slash\nLOCATION:Room 1\\, Floor 2\nDTSTART:20260305T090000"));
        Assert.Equal("A, B; C", e.Summary);
        Assert.Equal("line1\nline2\nline3 back\\slash", e.Description);
        Assert.Equal("Room 1, Floor 2", e.Location);
    }

    [Theory]
    [InlineData("PT90M", 90)]
    [InlineData("PT1H30M", 90)]
    [InlineData("PT45M", 45)]
    [InlineData("P1D", 1440)]
    [InlineData("P1W", 10080)]
    [InlineData("PT30S", 0.5)]
    public void Duration(string d, double minutes)
    {
        var e = Assert.Single(Parse($"SUMMARY:x\nDTSTART:20260305T090000\nDURATION:{d}"));
        Assert.Equal(minutes, (e.End - e.Start).TotalMinutes, 6);
    }

    [Fact] public void DtEndWinsOverDuration()
    {
        var e = Assert.Single(Parse("SUMMARY:x\nDTSTART:20260305T090000\nDTEND:20260305T100000\nDURATION:PT5H"));
        Assert.Equal(TimeSpan.FromHours(1), e.End - e.Start);
    }

    [Fact] public void Cancelled_Skipped() =>
        Assert.Empty(Parse("SUMMARY:x\nSTATUS:CANCELLED\nDTSTART:20260305T090000"));

    [Fact] public void CancelledCaseInsensitive() =>
        Assert.Empty(Parse("SUMMARY:x\nSTATUS:cancelled\nDTSTART:20260305T090000"));

    [Fact] public void Tentative_Flagged()
    {
        Assert.True(Assert.Single(Parse("SUMMARY:x\nSTATUS:TENTATIVE\nDTSTART:20260305T090000")).Tentative);
        Assert.False(Assert.Single(Parse("SUMMARY:x\nSTATUS:CONFIRMED\nDTSTART:20260305T090000")).Tentative);
    }

    [Fact] public void MissingSummary_Placeholder() =>
        Assert.Equal("(no title)", Assert.Single(Parse("DTSTART:20260305T090000")).Summary);

    [Fact] public void MissingDtStart_Skipped() => Assert.Empty(Parse("SUMMARY:x"));

    [Fact] public void Malformed_SkippedNotThrown_OthersKept()
    {
        var ics = Cal("SUMMARY:bad\nDTSTART:garbage", "SUMMARY:ok\nDTSTART:20260305T090000", "SUMMARY:bad2\nDTSTART:20260305T090000\nRRULE:FREQ=WEEKLY;COUNT=abc;INTERVAL=x");
        var r = IcsParser.Parse(ics, From, To);
        Assert.Contains(r, e => e.Summary == "ok");
        Assert.DoesNotContain(r, e => e.Summary == "bad");
    }

    [Fact] public void GarbageInput_ReturnsEmpty()
    {
        Assert.Empty(IcsParser.Parse("", From, To));
        Assert.Empty(IcsParser.Parse("hello world\nnot ics", From, To));
    }

    [Fact] public void LinesOutsideEvent_Ignored() =>
        Assert.Empty(IcsParser.Parse("BEGIN:VCALENDAR\r\nSUMMARY:x\r\nDTSTART:20260305T090000\r\nEND:VCALENDAR", From, To));

    [Fact] public void LfOnlyLineEndings()
    {
        var r = IcsParser.Parse("BEGIN:VCALENDAR\nBEGIN:VEVENT\nSUMMARY:x\nDTSTART:20260305T090000\nEND:VEVENT\nEND:VCALENDAR", From, To);
        Assert.Single(r);
    }

    [Fact] public void Window_FiltersNonOverlapping()
    {
        var body = "SUMMARY:x\nDTSTART:20260305T090000\nDTEND:20260305T100000";
        Assert.Empty(Parse(body, new DateTime(2026, 3, 6), new DateTime(2026, 3, 7)));
        Assert.Empty(Parse(body, new DateTime(2026, 3, 4), new DateTime(2026, 3, 5, 9, 0, 0)));
        Assert.Empty(Parse(body, new DateTime(2026, 3, 5, 10, 0, 0), new DateTime(2026, 3, 7)));
        Assert.Single(Parse(body, new DateTime(2026, 3, 5, 9, 30, 0), new DateTime(2026, 3, 7)));
    }

    [Fact] public void Results_SortedByStart()
    {
        var ics = Cal("SUMMARY:late\nDTSTART:20260305T150000", "SUMMARY:early\nDTSTART:20260305T080000");
        Assert.Equal(new[] { "early", "late" }, IcsParser.Parse(ics, From, To).Select(e => e.Summary));
    }

    [Fact] public void Url_And_JoinUrl_FromDescription()
    {
        var e = Assert.Single(Parse("SUMMARY:x\nDESCRIPTION:Join https://zoom.us/j/99 now\nDTSTART:20260305T090000"));
        Assert.Equal("https://zoom.us/j/99", e.JoinUrl);
    }

    [Fact] public void JoinUrl_FromUrlProperty()
    {
        var e = Assert.Single(Parse("SUMMARY:x\nURL:https://meet.google.com/abc-defg-hij\nDTSTART:20260305T090000"));
        Assert.Equal("https://meet.google.com/abc-defg-hij", e.JoinUrl);
    }

    // ---- recurrence (2026-03-02 is a Monday)

    [Fact] public void Rrule_DailyCount()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nRRULE:FREQ=DAILY;COUNT=3");
        Assert.Equal(new[] { 2, 3, 4 }, r.Select(e => e.Start.Day));
        Assert.All(r, e => Assert.Equal(9, e.Start.Hour));
    }

    [Fact] public void Rrule_DailyInterval()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nRRULE:FREQ=DAILY;INTERVAL=2;COUNT=3");
        Assert.Equal(new[] { 2, 4, 6 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Rrule_PreservesDuration()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nDTEND:20260302T101500\nRRULE:FREQ=DAILY;COUNT=2");
        Assert.All(r, e => Assert.Equal(TimeSpan.FromMinutes(75), e.End - e.Start));
    }

    [Fact] public void Rrule_WeeklyDefault_SameWeekday()
    {
        var r = Parse("SUMMARY:w\nDTSTART:20260302T090000\nRRULE:FREQ=WEEKLY;COUNT=3");
        Assert.Equal(new[] { 2, 9, 16 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Rrule_WeeklyByDay_Interval2()
    {
        var r = Parse("SUMMARY:w\nDTSTART:20260302T090000\nRRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE,FR;COUNT=6");
        Assert.Equal(new[] { 2, 4, 6, 16, 18, 20 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Rrule_WeeklyByDay_Interval1()
    {
        var r = Parse("SUMMARY:w\nDTSTART:20260302T090000\nRRULE:FREQ=WEEKLY;BYDAY=MO,WE,FR;COUNT=5");
        Assert.Equal(new[] { 2, 4, 6, 9, 11 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Rrule_WeeklyByDay_StartingMidWeek_SkipsEarlierDays()
    {
        // Wed 2026-03-04 start; BYDAY=MO,WE: first is Wed 4, next Mon 9
        var r = Parse("SUMMARY:w\nDTSTART:20260304T090000\nRRULE:FREQ=WEEKLY;BYDAY=MO,WE;COUNT=3");
        Assert.Equal(new[] { 4, 9, 11 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Rrule_Until_Inclusive()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nRRULE:FREQ=DAILY;UNTIL=20260305T090000");
        Assert.Equal(4, r.Count);
        Assert.Equal(5, r[^1].Start.Day);
    }

    [Fact] public void Rrule_UntilDateOnly()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nRRULE:FREQ=DAILY;UNTIL=20260304");
        Assert.Equal(2, r.Count); // 2nd and 3rd; 4th 09:00 is after 00:00 until
    }

    [Fact] public void Rrule_Monthly()
    {
        var r = Parse("SUMMARY:m\nDTSTART:20260115T090000\nRRULE:FREQ=MONTHLY;COUNT=3");
        Assert.Equal(new[] { 1, 2, 3 }, r.Select(e => e.Start.Month));
    }

    [Fact] public void Rrule_Yearly()
    {
        var r = Parse("SUMMARY:y\nDTSTART:20260115T090000\nRRULE:FREQ=YEARLY;COUNT=3");
        Assert.Equal(new[] { 2026, 2027, 2028 }, r.Select(e => e.Start.Year));
    }

    [Fact] public void Exdate_Excluded()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nEXDATE:20260303T090000\nRRULE:FREQ=DAILY;COUNT=3");
        Assert.Equal(new[] { 2, 4 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Exdate_MultipleValuesAndLines()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nEXDATE:20260303T090000,20260304T090000\nEXDATE:20260305T090000\nRRULE:FREQ=DAILY;COUNT=5");
        Assert.Equal(new[] { 2, 6 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Exdate_AllDayDate()
    {
        var r = Parse("SUMMARY:d\nDTSTART;VALUE=DATE:20260302\nEXDATE;VALUE=DATE:20260303\nRRULE:FREQ=DAILY;COUNT=3");
        Assert.Equal(new[] { 2, 4 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Rrule_WindowFilters_OccurrencesOutsideDropped()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nRRULE:FREQ=DAILY;COUNT=10", new DateTime(2026, 3, 4), new DateTime(2026, 3, 6));
        Assert.Equal(new[] { 4, 5 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Rrule_InfiniteRule_BoundedByWindow()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nRRULE:FREQ=DAILY", new DateTime(2026, 3, 2), new DateTime(2026, 3, 9));
        Assert.Equal(7, r.Count);
    }

    [Fact] public void Rrule_CountCountsExcludedOccurrences()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nEXDATE:20260302T090000\nRRULE:FREQ=DAILY;COUNT=2");
        Assert.Single(r);
    }

    [Fact] public void Rrule_DailyByDay()
    {
        var r = Parse("SUMMARY:d\nDTSTART:20260302T090000\nRRULE:FREQ=DAILY;BYDAY=MO,TU;COUNT=4");
        Assert.Equal(new[] { 2, 3, 9, 10 }, r.Select(e => e.Start.Day));
    }

    [Fact] public void Rrule_BydayWithOrdinalPrefix_Tolerated()
    {
        var r = Parse("SUMMARY:w\nDTSTART:20260302T090000\nRRULE:FREQ=WEEKLY;BYDAY=1MO;COUNT=2");
        Assert.Equal(2, r.Count);
    }

    [Fact] public void TryDate_Variants()
    {
        Assert.True(IcsParser.TryDate("", "20260305T101500", out var d, out var ad));
        Assert.Equal(new DateTime(2026, 3, 5, 10, 15, 0), d);
        Assert.False(ad);
        Assert.True(IcsParser.TryDate("VALUE=DATE", "20260305", out d, out ad));
        Assert.True(ad);
        Assert.False(IcsParser.TryDate("", "nonsense", out _, out _));
        Assert.True(IcsParser.TryDate("", "20260305", out _, out ad) && ad);
    }
}
