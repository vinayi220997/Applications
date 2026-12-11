using Ledge.Core;

namespace Ledge.Tests;

public class KeepAwakeTests : TempDirTest
{
    readonly FakeClock _clock = new();
    readonly List<(bool Sys, bool Disp)> _req = new();
    (bool Sys, bool Disp) Last => _req[^1];
    KeepAwake New(AwakeOptions? o = null, string? history = null) => new(o ?? new AwakeOptions(), (s, d) => _req.Add((s, d)), _clock, history);

    [Fact]
    public void Indefinite_keeps_awake_until_stopped()
    {
        var a = New();
        a.Start(AwakeMode.Indefinite);
        Assert.True(a.Active); Assert.Null(a.Remaining); Assert.Equal((true, false), Last);
        _clock.AdvanceMinutes(60 * 24 * 3); a.Tick(null);
        Assert.True(a.Active);
        a.Stop();
        Assert.False(a.Active); Assert.Equal((false, false), Last);
        Assert.Equal("Stopped", a.History.Single().EndReason);
    }

    [Fact]
    public void Timed_counts_down_warns_once_and_ends_by_itself()
    {
        var a = New(new AwakeOptions { WarnMinutes = 5 });
        TimeSpan? warned = null; var warnings = 0; string? ended = null;
        a.Warning += t => { warned = t; warnings++; };
        a.Ended += r => ended = r;
        a.Start(AwakeMode.Timed, TimeSpan.FromMinutes(30), display: true);
        Assert.Equal((true, true), Last);
        Assert.Equal(TimeSpan.FromMinutes(30), a.Remaining);
        _clock.AdvanceMinutes(15); a.Tick(null);
        Assert.Equal(0.5, a.Progress, 3);
        Assert.Equal(0, warnings);
        _clock.AdvanceMinutes(11); a.Tick(null); a.Tick(null);
        Assert.Equal(1, warnings); Assert.Equal(TimeSpan.FromMinutes(4), warned);
        _clock.AdvanceMinutes(4); a.Tick(null);
        Assert.False(a.Active); Assert.Equal("Time's up", ended); Assert.Equal((false, false), Last);
        Assert.Equal("Time's up", a.History.Single().EndReason);
    }

    [Fact]
    public void Short_sessions_get_no_warning()
    {
        var a = New(new AwakeOptions { WarnMinutes = 5 });
        var warnings = 0; a.Warning += _ => warnings++;
        a.Start(AwakeMode.Timed, TimeSpan.FromMinutes(5));
        _clock.AdvanceMinutes(3); a.Tick(null);
        Assert.Equal(0, warnings);
    }

    [Fact]
    public void Until_must_be_in_the_future_and_within_7_days()
    {
        var a = New();
        Assert.Throws<ArgumentException>(() => a.Start(AwakeMode.Until, until: _clock.Now.AddMinutes(-1)));
        Assert.Throws<ArgumentException>(() => a.Start(AwakeMode.Until, until: _clock.Now.AddDays(8)));
        Assert.Throws<ArgumentException>(() => a.Start(AwakeMode.Until));
        a.Start(AwakeMode.Until, until: _clock.Now.AddHours(2));
        Assert.Equal(TimeSpan.FromHours(2), a.Remaining);
        _clock.AdvanceMinutes(120); a.Tick(null);
        Assert.False(a.Active);
    }

    [Fact]
    public void Extend_and_reset_move_the_end()
    {
        var a = New();
        a.Start(AwakeMode.Timed, TimeSpan.FromMinutes(30));
        _clock.AdvanceMinutes(20);
        a.Extend(TimeSpan.FromMinutes(15));
        Assert.Equal(TimeSpan.FromMinutes(25), a.Remaining);
        Assert.Equal(_clock.Now.AddMinutes(25), a.History.Single().PlannedEnd);
        a.Reset();
        Assert.Equal(TimeSpan.FromMinutes(45), a.Remaining);
        a.Stop();
        a.Start(AwakeMode.Indefinite); a.Extend(TimeSpan.FromHours(1));
        Assert.Null(a.Remaining);
    }

    [Fact]
    public void Timed_duration_is_clamped_to_1_minute_and_7_days()
    {
        var a = New();
        a.Start(AwakeMode.Timed, TimeSpan.FromSeconds(5));
        Assert.Equal(TimeSpan.FromMinutes(1), a.Remaining);
        a.Start(AwakeMode.Timed, TimeSpan.FromDays(30));
        Assert.Equal(TimeSpan.FromMinutes(KeepAwake.MaxMinutes), a.Remaining);
        Assert.Equal("Changed", a.History[0].EndReason);
    }

    [Fact]
    public void Display_can_be_switched_while_running()
    {
        var a = New();
        a.Start(AwakeMode.Indefinite);
        a.SetDisplay(true);
        Assert.Equal((true, true), Last);
        a.SetDisplay(false);
        Assert.Equal((true, false), Last);
    }

    [Fact]
    public void Battery_rules_stop_the_session()
    {
        var a = New(new AwakeOptions { StopOnBattery = true });
        a.Start(AwakeMode.Indefinite);
        a.Tick(new PowerState(false, 80));
        Assert.True(a.Active);
        a.Tick(new PowerState(true, 80));
        Assert.False(a.Active); Assert.Equal("On battery", a.History.Last().EndReason);

        var b = New(new AwakeOptions { StopBelowPercent = 20 });
        b.Start(AwakeMode.Indefinite);
        b.Tick(new PowerState(true, 50));
        Assert.True(b.Active);
        b.Tick(new PowerState(true, 20));
        Assert.False(b.Active); Assert.Equal("Battery 20%", b.History.Last().EndReason);
    }

    [Fact]
    public void While_plugged_in_starts_and_stops_with_the_charger()
    {
        var a = New(new AwakeOptions { WhilePluggedIn = true, DefaultMode = AwakeMode.Indefinite });
        a.Tick(new PowerState(true, 60));
        Assert.False(a.Active);
        a.Tick(new PowerState(false, 60));
        Assert.True(a.Active); Assert.True(a.ByPower);
        a.Tick(new PowerState(true, 60));
        Assert.False(a.Active); Assert.Equal("Unplugged", a.History.Last().EndReason);
        // a session you started yourself is not stopped by unplugging
        a.Start(AwakeMode.Indefinite);
        a.Tick(new PowerState(false, 60)); a.Tick(new PowerState(true, 60));
        Assert.True(a.Active);
    }

    [Fact]
    public void Restore_resumes_the_last_session_or_starts_the_default()
    {
        var o = new AwakeOptions();
        var a = New(o);
        a.Start(AwakeMode.Timed, TimeSpan.FromMinutes(60), display: true);
        _clock.AdvanceMinutes(10);
        a.Shutdown();
        Assert.Equal((false, false), Last);
        Assert.Equal("Ledge closed", a.History.Last().EndReason);

        var b = New(o);
        b.Restore();
        Assert.True(b.Active); Assert.Equal(AwakeMode.Timed, b.Mode); Assert.True(b.Display);
        Assert.Equal(TimeSpan.FromMinutes(50), b.Remaining);

        // the end passed while Ledge was closed: nothing to resume
        b.Shutdown();
        _clock.AdvanceMinutes(60);
        var c = New(o); c.Restore();
        Assert.False(c.Active);

        var d = New(new AwakeOptions { OnLedgeStart = AwakeStartup.DefaultMode, DefaultMode = AwakeMode.Timed, DefaultMinutes = 15 });
        d.Restore();
        Assert.Equal(TimeSpan.FromMinutes(15), d.Remaining);

        var e = New(new AwakeOptions { OnLedgeStart = AwakeStartup.Off, LastMode = AwakeMode.Indefinite });
        e.Restore();
        Assert.False(e.Active);
    }

    [Fact]
    public void Presets_add_edit_remove_and_reject_duplicates()
    {
        var a = New();
        Assert.Equal(new[] { 5, 15, 30, 60, 120, 240, 480 }, a.Presets);
        Assert.True(a.AddPreset(90, out _));
        Assert.False(a.AddPreset(90, out var dup)); Assert.Contains("already", dup);
        Assert.False(a.AddPreset(60, out _));
        Assert.False(a.AddPreset(0, out _));
        Assert.Contains(90, a.Presets);
        Assert.True(a.EditPreset(90, 45, out _));
        Assert.DoesNotContain(90, a.Presets); Assert.Contains(45, a.Presets);
        Assert.False(a.EditPreset(60, 61, out _));
        Assert.True(a.RemovePreset(45));
        Assert.False(a.RemovePreset(60));
        Assert.Equal(7, a.Presets.Count);
    }

    [Fact]
    public void History_is_saved_trimmed_and_cleared()
    {
        var path = Path.Combine(Dir, "awake.json");
        var o = new AwakeOptions { HistoryDays = 2 };
        var a = New(o, path);
        a.Start(AwakeMode.Indefinite); _clock.AdvanceMinutes(5); a.Stop();
        Assert.Single(New(o, path).History);
        _clock.Advance(TimeSpan.FromDays(3));
        a.Start(AwakeMode.Indefinite);
        Assert.Single(a.History);   // the old one fell out
        a.ClearHistory();
        Assert.Single(a.History);   // the running one stays
        a.Stop(); a.ClearHistory();
        Assert.Empty(New(o, path).History);

        var off = New(new AwakeOptions { KeepHistory = false });
        off.Start(AwakeMode.Indefinite); off.Stop();
        Assert.Empty(off.History);
    }

    [Theory]
    [InlineData(5, "5 min")] [InlineData(60, "1 h")] [InlineData(90, "1 h 30 min")] [InlineData(480, "8 h")]
    public void Labels(int m, string s) => Assert.Equal(s, KeepAwake.Label(m));

    [Fact]
    public void Options_normalize()
    {
        var o = new AwakeOptions { DefaultMinutes = 0, CustomPresets = new() { 60, 7, 7, -3, 99999 }, StopBelowPercent = 200, HistoryDays = 0 };
        o.Normalize();
        Assert.Equal(1, o.DefaultMinutes);
        Assert.Equal(new[] { 7 }, o.CustomPresets);
        Assert.Equal(95, o.StopBelowPercent);
        Assert.Equal(1, o.HistoryDays);
    }
}

public class RulerMathTests
{
    [Fact]
    public void Pixel_ticks_label_every_100()
    {
        var t = RulerMath.Ticks(300, RulerUnit.Pixels, 4);
        Assert.Equal(61, t.Count);
        Assert.Equal(new[] { "0", "100", "200", "300" }, t.Where(x => x.Label != null).Select(x => x.Label));
        Assert.Equal(1, t.Single(x => x.Pos == 10).Level);
        Assert.Equal(2, t.Single(x => x.Pos == 5).Level);
    }

    [Fact]
    public void Millimetre_and_centimetre_ticks_match_real_size()
    {
        const double ppm = 4;   // ~101.6 dpi
        var mm = RulerMath.Ticks(200, RulerUnit.Millimeters, ppm);
        Assert.Equal(51, mm.Count);
        Assert.Equal(40, mm.Single(x => x.Label == "10").Pos, 6);
        Assert.Equal(1, mm.Single(x => Math.Abs(x.Pos - 20) < 1e-9).Level);
        var cm = RulerMath.Ticks(200, RulerUnit.Centimeters, ppm);
        Assert.Equal(40, cm.Single(x => x.Label == "1").Pos, 6);
    }

    [Fact]
    public void Ticks_too_close_together_are_left_out_and_labels_spread()
    {
        var t = RulerMath.Ticks(400, RulerUnit.Millimeters, 2);   // 1 mm = 2 px: short ticks hidden
        Assert.DoesNotContain(t, x => x.Level == 2);
        Assert.Contains(t, x => x.Level == 1);
        var labels = t.Where(x => x.Label != null).Select(x => x.Pos).ToList();
        Assert.True(labels.Zip(labels.Skip(1), (a, b) => b - a).All(d => d >= 40));
    }

    [Fact]
    public void Inch_ticks_are_eighths()
    {
        var t = RulerMath.Ticks(96, RulerUnit.Inches, 96 / 25.4);
        Assert.Equal(9, t.Count);
        Assert.Equal(96, t.Single(x => x.Label == "1").Pos, 6);
        Assert.Equal(1, t.Single(x => Math.Abs(x.Pos - 48) < 1e-9).Level);
    }

    [Fact]
    public void Format_in_each_unit()
    {
        Assert.Equal("120 px", RulerMath.Format(120, RulerUnit.Pixels, 4));
        Assert.Equal("30 mm", RulerMath.Format(120, RulerUnit.Millimeters, 4));
        Assert.Equal("3.00 cm", RulerMath.Format(120, RulerUnit.Centimeters, 4));
        Assert.Equal("1.00 in", RulerMath.Format(96, RulerUnit.Inches, 96 / 25.4));
    }

    [Fact]
    public void Scale_prefers_calibration_then_monitor_then_dpi()
    {
        Assert.Equal(5, RulerMath.PxPerMm(5, 3.5, 1));
        Assert.Equal(3.5, RulerMath.PxPerMm(0, 3.5, 1));
        Assert.Equal(96 * 1.5 / 25.4, RulerMath.PxPerMm(0, null, 1.5), 6);
        Assert.Equal(96 / 25.4, RulerMath.PxPerMm(0, 200, 1), 6);
    }

    [Fact]
    public void Calibrate_from_a_bank_card()
    {
        Assert.Equal(4, RulerMath.Calibrate(342.4, 85.6), 6);
        Assert.Throws<ArgumentException>(() => RulerMath.Calibrate(0, 85.6));
        Assert.Throws<ArgumentException>(() => RulerMath.Calibrate(342, 0));
        Assert.Throws<ArgumentException>(() => RulerMath.Calibrate(20, 85.6));
    }

    [Fact]
    public void Options_normalize()
    {
        var o = new RulerOptions { Length = 5, Thickness = 999, Opacity = 0, Angle = -90, CalibratedPxPerMm = 500, Color = "red" };
        o.Normalize();
        Assert.Equal((100, 200, 0.2, 270.0, 0.0, "#FFD54F"), (o.Length, o.Thickness, o.Opacity, o.Angle, o.CalibratedPxPerMm, o.Color));
    }
}
