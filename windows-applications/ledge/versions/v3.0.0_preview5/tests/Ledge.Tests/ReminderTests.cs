using Ledge.Core;

namespace Ledge.Tests;

public class ReminderServiceTests : TempDirTest
{
    readonly FakeClock _clock = new();
    ReminderService New() => new(P("r.json"), _clock);

    [Fact]
    public void Add_SetsDueAndTrimsText()
    {
        var s = New();
        var r = s.Add("  call mom  ", 30);
        Assert.Equal("call mom", r.Text);
        Assert.Equal(_clock.Now.AddMinutes(30), r.Due);
        Assert.Equal(_clock.Now, r.Created);
        Assert.False(r.Fired);
        Assert.Single(s.Reminders);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(180)]
    public void Add_AcceptsBounds(int m) => Assert.NotNull(New().Add("x", m));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(181)]
    public void Add_RejectsOutOfRange(int m) => Assert.Throws<ArgumentOutOfRangeException>(() => New().Add("x", m));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Add_RejectsBlankText(string t) => Assert.Throws<ArgumentException>(() => New().Add(t, 10));

    [Theory]
    [InlineData("10", 10)]
    [InlineData("10m", 10)]
    [InlineData("1h", 60)]
    [InlineData("1h30m", 90)]
    [InlineData("1 h 30 m", 90)]
    [InlineData("90 min", 90)]
    [InlineData("90 mins", 90)]
    [InlineData("45 minutes", 45)]
    [InlineData("2 hours", 120)]
    [InlineData("2hrs", 120)]
    [InlineData(" 5 ", 5)]
    [InlineData("1H30M", 90)]
    public void ParseMinutes_Valid(string text, int expected) => Assert.Equal(expected, ReminderService.ParseMinutes(text));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("h")]
    [InlineData("30m1h")]
    [InlineData("1.5h")]
    public void ParseMinutes_Invalid(string text) => Assert.Null(ReminderService.ParseMinutes(text));

    [Fact]
    public void Progress_And_Remaining()
    {
        var s = New();
        var r = s.Add("x", 10);
        Assert.Equal(0, s.Progress(r), 6);
        _clock.AdvanceMinutes(5);
        Assert.Equal(0.5, s.Progress(r), 6);
        Assert.Equal(TimeSpan.FromMinutes(5), s.Remaining(r));
        _clock.AdvanceMinutes(60);
        Assert.Equal(1, s.Progress(r), 6);
        Assert.Equal(TimeSpan.Zero, s.Remaining(r));
    }

    [Fact]
    public void CollectDue_FiresOnce()
    {
        var s = New();
        s.Add("soon", 5); s.Add("later", 60);
        Assert.Empty(s.CollectDue());
        _clock.AdvanceMinutes(5);
        var due = s.CollectDue();
        Assert.Single(due);
        Assert.Equal("soon", due[0].Text);
        Assert.True(due[0].Fired);
        Assert.Empty(s.CollectDue());
        _clock.AdvanceMinutes(60);
        Assert.Equal("later", Assert.Single(s.CollectDue()).Text);
    }

    [Fact]
    public void Snooze_ReschedulesAndRearms()
    {
        var s = New();
        var r = s.Add("x", 5);
        _clock.AdvanceMinutes(6);
        s.CollectDue();
        s.Snooze(r.Id);
        Assert.False(r.Fired);
        Assert.Equal(_clock.Now.AddMinutes(5), r.Due);
        Assert.Empty(s.CollectDue());
        _clock.AdvanceMinutes(5);
        Assert.Single(s.CollectDue());
    }

    [Fact]
    public void Snooze_CustomMinutes_AndUnknownId()
    {
        var s = New();
        var r = s.Add("x", 5);
        s.Snooze(r.Id, 20);
        Assert.Equal(_clock.Now.AddMinutes(20), r.Due);
        s.Snooze("missing");
        Assert.Single(s.Reminders);
    }

    [Fact]
    public void Dismiss_Removes()
    {
        var s = New();
        var r = s.Add("x", 5);
        s.Add("y", 5);
        s.Dismiss(r.Id);
        Assert.Equal("y", Assert.Single(s.Reminders).Text);
    }

    [Fact]
    public void Persistence_Reloads()
    {
        var s = New();
        s.Add("x", 5);
        var s2 = New();
        var r = Assert.Single(s2.Reminders);
        Assert.Equal("x", r.Text);
        Assert.Equal(_clock.Now.AddMinutes(5), r.Due);
    }

    [Fact]
    public void Changed_Raised()
    {
        var s = New();
        var n = 0;
        s.Changed += () => n++;
        var r = s.Add("x", 5);
        s.Snooze(r.Id);
        s.Dismiss(r.Id);
        Assert.Equal(3, n);
    }

    [Fact]
    public void Links_ExtractedAndTrimmed()
    {
        var r = new Reminder { Text = "read https://a.com/x, then (https://b.org/y?q=1). Also http://c.net;" };
        Assert.Equal(new[] { "https://a.com/x", "https://b.org/y?q=1", "http://c.net" }, r.Links.ToArray());
        Assert.Empty(new Reminder { Text = "no links here" }.Links);
    }
}
