using Ledge.Core;

namespace Ledge.Tests;

public class AlarmTests : TempDirTest
{
    static readonly DateTime Mon = new(2026, 12, 7, 7, 0, 0);   // a Monday

    static ReminderSchedule S(RepeatKind k, params string[] times) { var s = new ReminderSchedule { Repeat = k, Times = times.ToList(), StartDate = Mon.Date }; s.Normalize(); return s; }

    [Theory]
    [InlineData("7:30", 7, 30)]
    [InlineData("0730", 7, 30)]
    [InlineData("7", 7, 0)]
    [InlineData("7pm", 19, 0)]
    [InlineData("12am", 0, 0)]
    [InlineData("12:15 pm", 12, 15)]
    [InlineData("23.45", 23, 45)]
    public void Times_are_read(string text, int h, int m)
    {
        Assert.True(ReminderSchedule.TryTime(text, out var t));
        Assert.Equal(new TimeSpan(h, m, 0), t);
    }

    [Theory]
    [InlineData("25:00")]
    [InlineData("7:61")]
    [InlineData("13pm")]
    [InlineData("noon")]
    public void Bad_times_are_refused(string text) => Assert.False(ReminderSchedule.TryTime(text, out _));

    [Fact]
    public void Several_times_a_day_ring_in_order_then_tomorrow()
    {
        var s = S(RepeatKind.Daily, "18:00", "08:00", "12:30");
        Assert.Equal(new[] { "08:00", "12:30", "18:00" }, s.Times);
        var up = s.Upcoming(Mon, 4);
        Assert.Equal(new[] { Mon.Date.AddHours(8), Mon.Date.AddHours(12.5), Mon.Date.AddHours(18), Mon.Date.AddDays(1).AddHours(8) }, up);
    }

    [Fact]
    public void Once_rings_once()
    {
        var s = S(RepeatKind.Once, "09:00");
        Assert.Equal(Mon.Date.AddHours(9), s.Next(Mon));
        Assert.Null(s.Next(Mon.Date.AddHours(9)));
    }

    [Fact]
    public void Weekdays_skip_the_weekend()
    {
        var s = S(RepeatKind.Weekdays, "07:30");
        var fri = Mon.Date.AddDays(4).AddHours(8);
        Assert.Equal(Mon.Date.AddDays(7).AddHours(7.5), s.Next(fri));
    }

    [Fact]
    public void Chosen_days_of_the_week()
    {
        var s = S(RepeatKind.Weekly, "10:00");
        s.Days = new() { DayOfWeek.Wednesday, DayOfWeek.Saturday };
        var up = s.Upcoming(Mon, 3);
        Assert.Equal(new[] { DayOfWeek.Wednesday, DayOfWeek.Saturday, DayOfWeek.Wednesday }, up.Select(d => d.DayOfWeek));
        Assert.Equal("Wed, Sat at 10:00", s.Describe());
    }

    [Fact]
    public void Every_n_days_counts_from_the_start()
    {
        var s = S(RepeatKind.EveryNDays, "06:00"); s.EveryDays = 3;
        var up = s.Upcoming(Mon, 3);
        Assert.Equal(new[] { Mon.Date.AddHours(6 + 24 * 3), Mon.Date.AddHours(6 + 24 * 6), Mon.Date.AddHours(6 + 24 * 9) }, up);   // today's 06:00 has passed
    }

    [Fact]
    public void Custom_frequency_every_90_minutes_between_two_times()
    {
        var s = new ReminderSchedule { Repeat = RepeatKind.Interval, IntervalMinutes = 90, IntervalFrom = "09:00", IntervalTo = "13:00", StartDate = Mon.Date };
        s.Normalize();
        var up = s.Upcoming(Mon, 4);
        Assert.Equal(new[] { 9.0, 10.5, 12.0, 24 + 9.0 }, up.Select(d => (d - Mon.Date).TotalHours));
        Assert.Equal("Every 1 h 30 min from 09:00 to 13:00", s.Describe());
    }

    [Fact]
    public void Monthly_on_the_31st_uses_the_last_day_of_short_months()
    {
        var s = S(RepeatKind.Monthly, "09:00"); s.DayOfMonth = 31;
        var up = s.Upcoming(new DateTime(2027, 1, 31, 10, 0, 0), 2);
        Assert.Equal(new DateTime(2027, 2, 28, 9, 0, 0), up[0]);
        Assert.Equal(new DateTime(2027, 3, 31, 9, 0, 0), up[1]);
    }

    [Fact]
    public void End_date_stops_the_schedule_and_problems_are_explained()
    {
        var s = S(RepeatKind.Daily, "08:00"); s.EndDate = Mon.Date.AddDays(1);
        Assert.Equal(2, s.Upcoming(Mon, 10).Count);
        Assert.Equal("Choose at least one day.", S(RepeatKind.Weekly, "08:00").Problem());
        Assert.Equal("Add at least one time.", S(RepeatKind.Daily).Problem());
    }

    [Fact]
    public void Alarm_fires_snoozes_within_its_limit_then_moves_to_the_next_time()
    {
        var clock = new FakeClock { Now = Mon };
        var svc = new ReminderService(P("r.json"), clock);
        var r = svc.AddAlarm("Stand up", S(RepeatKind.Daily, "08:00"), new AlertOptions { MaxSnoozes = 2, SnoozeMinutes = 10 });
        Assert.Equal(Mon.Date.AddHours(8), r.Due);
        clock.Now = Mon.Date.AddHours(8);
        Assert.Single(svc.CollectDue());
        Assert.True(svc.Snooze(r.Id, 10));
        Assert.Equal(Mon.Date.AddHours(8).AddMinutes(10), r.Due);
        clock.Now = r.Due; svc.CollectDue();
        Assert.True(svc.Snooze(r.Id, 10));
        clock.Now = r.Due; svc.CollectDue();
        Assert.False(svc.Snooze(r.Id, 10));          // used up
        svc.Dismiss(r.Id);
        Assert.Contains(r, svc.Reminders);           // repeating: kept for tomorrow
        Assert.Equal(Mon.Date.AddDays(1).AddHours(8), r.Due);
        Assert.Equal(0, r.Snoozes);
        // reloaded from disk
        var again = new ReminderService(P("r.json"), clock);
        Assert.Equal(ReminderKind.Alarm, again.Reminders[0].Kind);
        Assert.Equal(2, again.Reminders[0].Alert!.MaxSnoozes);
    }

    [Fact]
    public void Missed_alarm_rings_again_then_gives_up_until_next_time()
    {
        var clock = new FakeClock { Now = Mon };
        var svc = new ReminderService(P("r.json"), clock);
        var r = svc.AddAlarm("Pills", S(RepeatKind.Daily, "08:00"), new AlertOptions { RepeatIfMissed = 1, SnoozeMinutes = 5 });
        clock.Now = r.Due; svc.CollectDue();
        Assert.True(svc.Missed(r.Id));
        Assert.Equal(Mon.Date.AddHours(8).AddMinutes(5), r.Due);
        clock.Now = r.Due; svc.CollectDue();
        Assert.False(svc.Missed(r.Id));
        Assert.Equal(Mon.Date.AddDays(1).AddHours(8), r.Due);
    }

    [Fact]
    public void Once_alarm_goes_away_when_dismissed_and_later_doesnt_use_a_snooze()
    {
        var clock = new FakeClock { Now = Mon };
        var svc = new ReminderService(P("r.json"), clock);
        var r = svc.AddAlarm("Call", S(RepeatKind.Once, "09:00"), new AlertOptions { MaxSnoozes = 0 });
        clock.Now = r.Due; svc.CollectDue();
        Assert.False(svc.Snooze(r.Id));
        svc.Later(r.Id, 60);
        Assert.Equal(0, r.Snoozes);
        Assert.Equal(clock.Now.AddMinutes(60), r.Due);
        svc.Dismiss(r.Id);
        Assert.Empty(svc.Reminders);
    }

    [Fact]
    public void Disabled_alarms_dont_ring_and_old_timer_files_still_load()
    {
        var clock = new FakeClock { Now = Mon };
        File.WriteAllText(P("old.json"), "[{\"id\":\"a\",\"text\":\"tea\",\"created\":\"2026-12-07T06:50:00\",\"due\":\"2026-12-07T07:00:00\",\"fired\":false}]");
        var svc = new ReminderService(P("old.json"), clock);
        Assert.Equal(ReminderKind.Timer, svc.Reminders[0].Kind);
        Assert.True(svc.Reminders[0].Enabled);
        svc.SetEnabled("a", false);
        Assert.Empty(svc.CollectDue());
        svc.SetEnabled("a", true);
        Assert.Single(svc.CollectDue());
    }

    [Fact]
    public void Sounds_are_valid_wav_and_sums_check()
    {
        foreach (var (id, _) in AlarmSounds.All)
        {
            var wav = AlarmSounds.Wav(id);
            Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
            Assert.True(wav.Length > 10000);
        }
        var f = AlarmSounds.File("bell", P("snd"));
        Assert.True(File.Exists(f));
        var (q, a) = AlarmChallenge.NewSum(new Random(1));
        Assert.True(AlarmChallenge.CheckSum(a.ToString(), a));
        Assert.False(AlarmChallenge.CheckSum("x", a));
        Assert.True(AlarmChallenge.CheckWord(" AWAKE ", "awake"));
        Assert.Contains(q.Contains('+') ? "+" : "−", q);
    }
}
