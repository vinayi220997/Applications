using Ledge.Core;

namespace Ledge.Tests;

public class PomodoroTimerTests
{
    readonly FakeClock _clock = new();
    PomodoroTimer New(int rounds = 4) => new(_clock) { Focus = TimeSpan.FromMinutes(25), ShortBreak = TimeSpan.FromMinutes(5), LongBreak = TimeSpan.FromMinutes(15), RoundsBeforeLongBreak = rounds };

    void Run(PomodoroTimer t, double minutes) { _clock.AdvanceMinutes(minutes); t.Tick(); }

    [Fact]
    public void StartsIdle()
    {
        var t = New();
        Assert.Equal(PomodoroPhase.Idle, t.Phase);
        Assert.Equal(TimeSpan.FromMinutes(25), t.Remaining);
        Assert.Equal(0, t.Progress);
        t.Tick();
        Assert.Equal(PomodoroPhase.Idle, t.Phase);
    }

    [Fact]
    public void Start_EntersFocus()
    {
        var t = New();
        t.Start();
        Assert.Equal(PomodoroPhase.Focus, t.Phase);
        Assert.Equal(TimeSpan.FromMinutes(25), t.Remaining);
    }

    [Fact]
    public void Progress_TracksElapsed()
    {
        var t = New();
        t.Start();
        _clock.AdvanceMinutes(5);
        Assert.Equal(0.2, t.Progress, 6);
        Assert.Equal(TimeSpan.FromMinutes(20), t.Remaining);
    }

    [Fact]
    public void FullCycle_FocusShortLongWithFourRounds()
    {
        var t = New(4);
        var seq = new List<PomodoroPhase> { };
        t.Start();
        for (var i = 0; i < 8; i++)
        {
            seq.Add(t.Phase);
            Run(t, t.Phase == PomodoroPhase.Focus ? 25 : t.Phase == PomodoroPhase.ShortBreak ? 5 : 15);
        }
        Assert.Equal(new[]
        {
            PomodoroPhase.Focus, PomodoroPhase.ShortBreak, PomodoroPhase.Focus, PomodoroPhase.ShortBreak,
            PomodoroPhase.Focus, PomodoroPhase.ShortBreak, PomodoroPhase.Focus, PomodoroPhase.LongBreak,
        }, seq);
        Assert.Equal(PomodoroPhase.Focus, t.Phase);
        Assert.Equal(4, t.CompletedFocusRounds);
    }

    [Fact]
    public void LongBreak_EveryNthRound_Repeats()
    {
        var t = New(2);
        var phases = new List<PomodoroPhase>();
        t.PhaseCompleted += (_, next) => phases.Add(next);
        t.Start();
        for (var i = 0; i < 6; i++) Run(t, 25);   // oversleeping is fine: one phase per Tick
        // focus->short, short->focus, focus->long, long->focus, focus->short, short->focus
        Assert.Equal(new[] { PomodoroPhase.ShortBreak, PomodoroPhase.Focus, PomodoroPhase.LongBreak, PomodoroPhase.Focus, PomodoroPhase.ShortBreak, PomodoroPhase.Focus }, phases);
    }

    [Fact]
    public void PhaseCompleted_ReportsOldAndNew()
    {
        var t = New();
        var calls = new List<(PomodoroPhase, PomodoroPhase)>();
        t.PhaseCompleted += (o, n) => calls.Add((o, n));
        t.Start();
        Run(t, 24);
        Assert.Empty(calls);
        Run(t, 1);
        Assert.Equal(new[] { (PomodoroPhase.Focus, PomodoroPhase.ShortBreak) }, calls);
        Assert.Equal(TimeSpan.FromMinutes(5), t.Remaining);
        Run(t, 5);
        Assert.Equal((PomodoroPhase.ShortBreak, PomodoroPhase.Focus), calls[1]);
    }

    [Fact]
    public void PauseResume_KeepsRemaining()
    {
        var t = New();
        t.Start();
        _clock.AdvanceMinutes(10);
        t.Pause();
        Assert.True(t.Paused);
        Assert.Equal(TimeSpan.FromMinutes(15), t.Remaining);
        _clock.AdvanceMinutes(120);
        t.Tick();
        Assert.Equal(PomodoroPhase.Focus, t.Phase);
        Assert.Equal(TimeSpan.FromMinutes(15), t.Remaining);
        t.Start();
        Assert.False(t.Paused);
        _clock.AdvanceMinutes(14);
        t.Tick();
        Assert.Equal(PomodoroPhase.Focus, t.Phase);
        _clock.AdvanceMinutes(1);
        t.Tick();
        Assert.Equal(PomodoroPhase.ShortBreak, t.Phase);
    }

    [Fact]
    public void Pause_WhenIdleOrAlreadyPaused_IsNoOp()
    {
        var t = New();
        t.Pause();
        Assert.False(t.Paused);
        t.Start();
        _clock.AdvanceMinutes(5);
        t.Pause();
        _clock.AdvanceMinutes(5);
        t.Pause();
        Assert.Equal(TimeSpan.FromMinutes(20), t.Remaining);
    }

    [Fact]
    public void Skip_AdvancesWithoutEvent()
    {
        var t = New();
        var raised = 0;
        t.PhaseCompleted += (_, _) => raised++;
        t.Start();
        t.Skip();
        Assert.Equal(PomodoroPhase.ShortBreak, t.Phase);
        Assert.Equal(1, t.CompletedFocusRounds);
        t.Skip();
        Assert.Equal(PomodoroPhase.Focus, t.Phase);
        Assert.Equal(0, raised);
    }

    [Fact]
    public void Skip_WhenIdle_StaysIdle()
    {
        var t = New();
        t.Skip();
        Assert.Equal(PomodoroPhase.Idle, t.Phase);
    }

    [Fact]
    public void Skip_WhilePaused_StartsNextPhaseRunning()
    {
        var t = New();
        t.Start(); t.Pause(); t.Skip();
        Assert.False(t.Paused);
        Assert.Equal(TimeSpan.FromMinutes(5), t.Remaining);
    }

    [Fact]
    public void Reset_ReturnsToIdle()
    {
        var t = New();
        t.Start(); t.Skip(); t.Skip();
        t.Pause();
        t.Reset();
        Assert.Equal(PomodoroPhase.Idle, t.Phase);
        Assert.False(t.Paused);
        Assert.Equal(0, t.CompletedFocusRounds);
        Assert.Equal(TimeSpan.FromMinutes(25), t.Remaining);
    }

    [Fact]
    public void Remaining_NeverNegative()
    {
        var t = New();
        t.Start();
        _clock.AdvanceMinutes(100);
        Assert.Equal(TimeSpan.Zero, t.Remaining);
    }

    [Fact]
    public void CustomLengths_AreUsed()
    {
        var t = New();
        t.Focus = TimeSpan.FromMinutes(1);
        t.Start();
        Run(t, 1);
        Assert.Equal(PomodoroPhase.ShortBreak, t.Phase);
    }
}
