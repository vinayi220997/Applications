using Ledge.Core;

namespace Ledge.Tests;

public class CalendarToolsTests : TempDirTest
{
    [Fact]
    public void MonthGrid_Has42ConsecutiveDays()
    {
        var g = CalendarTools.MonthGrid(2026, 12, DayOfWeek.Sunday);
        Assert.Equal(42, g.Length);
        for (var i = 1; i < g.Length; i++) Assert.Equal(g[i - 1].AddDays(1), g[i]);
    }

    [Fact]
    public void MonthGrid_SundayStart_December2026()
    {
        // 1 Dec 2026 is a Tuesday
        var g = CalendarTools.MonthGrid(2026, 12, DayOfWeek.Sunday);
        Assert.Equal(new DateTime(2026, 11, 29), g[0]);
        Assert.Equal(DayOfWeek.Sunday, g[0].DayOfWeek);
        Assert.Equal(new DateTime(2026, 12, 1), g[2]);
    }

    [Fact]
    public void MonthGrid_MondayStart_December2026()
    {
        var g = CalendarTools.MonthGrid(2026, 12, DayOfWeek.Monday);
        Assert.Equal(new DateTime(2026, 11, 30), g[0]);
        Assert.Equal(DayOfWeek.Monday, g[0].DayOfWeek);
        Assert.Equal(new DateTime(2026, 12, 1), g[1]);
    }

    [Fact]
    public void MonthGrid_MonthStartingOnFirstDay_HasNoLeadingDays()
    {
        // 1 Feb 2026 is a Sunday
        Assert.Equal(new DateTime(2026, 2, 1), CalendarTools.MonthGrid(2026, 2, DayOfWeek.Sunday)[0]);
        Assert.Equal(new DateTime(2026, 1, 26), CalendarTools.MonthGrid(2026, 2, DayOfWeek.Monday)[0]);
    }

    [Theory]
    [InlineData(2026, 1)]
    [InlineData(2024, 2)]
    [InlineData(2026, 12)]
    public void MonthGrid_ContainsWholeMonth(int y, int m)
    {
        foreach (var first in new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Saturday })
        {
            var g = CalendarTools.MonthGrid(y, m, first);
            Assert.Equal(DateTime.DaysInMonth(y, m), g.Count(d => d.Month == m && d.Year == y));
            Assert.Equal(first, g[0].DayOfWeek);
        }
    }

    [Theory]
    [InlineData(2026, 1, 1, 1)]
    [InlineData(2020, 12, 31, 53)]
    [InlineData(2024, 12, 30, 1)]
    public void IsoWeek(int y, int m, int d, int week) => Assert.Equal(week, CalendarTools.IsoWeek(new DateTime(y, m, d)));

    [Fact]
    public void FindZone_Utc_AndUnknown()
    {
        Assert.NotNull(CalendarTools.FindZone("UTC"));
        Assert.Null(CalendarTools.FindZone("Not/AZone"));
    }

    [Theory]
    [InlineData("America/New_York", "New York")]
    [InlineData("UTC", "UTC")]
    [InlineData("Asia/Kolkata", "Kolkata")]
    public void ZoneLabel(string id, string label) => Assert.Equal(label, CalendarTools.ZoneLabel(id));

    [Fact]
    public void WorldClockStore_DefaultsAndPersistence()
    {
        var s = new WorldClockStore(P("w.json"));
        Assert.Equal(new[] { "UTC" }, s.Zones);
        s.Add("UTC"); s.Add("Not/AZone");
        Assert.Single(s.Zones);
        s.Remove("UTC");
        Assert.Empty(new WorldClockStore(P("w.json")).Zones);
    }
}
