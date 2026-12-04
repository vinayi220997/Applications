using Ledge.Core;

namespace Ledge.Tests;

public class ActivityTrackerTests
{
    [Fact]
    public void UsedToolStaysActiveForTheWindowThenGoesIdle()
    {
        var c = new FakeClock();
        var t = new ActivityTracker(c) { Window = TimeSpan.FromMinutes(10) };
        Assert.False(t.IsActive("units"));
        t.Touch("units");
        Assert.True(t.IsActive("units"));
        Assert.Equal(1, t.Fraction("units"), 3);
        c.AdvanceMinutes(5);
        Assert.Equal(0.5, t.Fraction("units"), 3);
        c.AdvanceMinutes(5.01);
        Assert.False(t.IsActive("units"));
        Assert.Equal(TimeSpan.Zero, t.Remaining("units"));
        Assert.Empty(t.Active());
    }

    [Fact]
    public void UsingAgainResetsTheTimer()
    {
        var c = new FakeClock();
        var t = new ActivityTracker(c) { Window = TimeSpan.FromMinutes(10) };
        t.Touch("color");
        c.AdvanceMinutes(9);
        t.Touch("color");
        c.AdvanceMinutes(9);
        Assert.True(t.IsActive("color"));
        Assert.Equal(TimeSpan.FromMinutes(1), t.Remaining("color"));
    }

    [Fact]
    public void ComesBackImmediatelyAfterGoingIdle()
    {
        var c = new FakeClock();
        var t = new ActivityTracker(c) { Window = TimeSpan.FromMinutes(1) };
        t.Touch("url");
        c.AdvanceMinutes(5);
        Assert.False(t.IsActive("url"));
        t.Touch("url");
        Assert.Equal(new[] { "url" }, t.Active());
    }

    [Fact]
    public void ActiveIsMostRecentFirstAndRaisesUsed()
    {
        var c = new FakeClock();
        var t = new ActivityTracker(c);
        var used = new List<string>();
        t.Used += used.Add;
        t.Touch("a"); c.AdvanceMinutes(1); t.Touch("b"); c.AdvanceMinutes(1); t.Touch("a");
        Assert.Equal(new[] { "a", "b" }, t.Active());
        Assert.Equal(new[] { "a", "b", "a" }, used);
        t.Forget("a");
        Assert.Equal(new[] { "b" }, t.Active());
    }

    [Fact]
    public void ShorterWindowAppliesImmediately()
    {
        var c = new FakeClock();
        var t = new ActivityTracker(c) { Window = TimeSpan.FromMinutes(30) };
        t.Touch("a");
        c.AdvanceMinutes(10);
        t.Window = TimeSpan.FromMinutes(5);
        Assert.False(t.IsActive("a"));
    }
}

public class SmartLayoutTests
{
    static readonly string[] Enabled = { "clipboard", "deck", "media", "units", "color", "url", "calendar" };

    [Fact]
    public void PinnedStayActiveComeFirstRestGoToBackground()
    {
        var p = SmartLayout.Arrange(Enabled, new[] { "clipboard", "calendar" }, new[] { "url", "units" }, Array.Empty<string>());
        Assert.Equal(new[] { "url", "units" }, p.Active);
        Assert.Equal(new[] { "clipboard", "calendar" }, p.Pinned);
        Assert.Equal(new[] { "deck", "media", "color" }, p.Background);
    }

    [Fact]
    public void LiveToolsJoinActiveAfterRecentOnes()
    {
        var p = SmartLayout.Arrange(Enabled, new[] { "clipboard" }, new[] { "color" }, new[] { "media" });
        Assert.Equal(new[] { "color", "media" }, p.Active);
    }

    [Fact]
    public void PinnedOrDisabledToolsNeverAppearInActive()
    {
        var p = SmartLayout.Arrange(Enabled, new[] { "units" }, new[] { "units", "finder" }, new[] { "finder" });
        Assert.Empty(p.Active);
        Assert.DoesNotContain("finder", p.Background);
    }

    [Fact]
    public void ActiveSectionIsCapped()
    {
        var p = SmartLayout.Arrange(Enabled, Array.Empty<string>(), Enabled, Array.Empty<string>(), maxActive: 3);
        Assert.Equal(3, p.Active.Count);
        Assert.Equal(4, p.Background.Count);
    }

    [Fact]
    public void EveryEnabledToolEndsUpSomewhereExactlyOnce()
    {
        var p = SmartLayout.Arrange(Enabled, new[] { "deck" }, new[] { "url", "url" }, new[] { "media", "deck" });
        var all = p.Active.Concat(p.Pinned).Concat(p.Background).ToList();
        Assert.Equal(Enabled.OrderBy(x => x), all.OrderBy(x => x));
    }

    [Fact]
    public void RecentClipsRespectTimeWindowMaxAndPins()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0);
        var items = new List<ClipItem>
        {
            new() { Text = "old", Copied = now.AddMinutes(-40) },
            new() { Text = "pinned-old", Copied = now.AddMinutes(-400), Pinned = true },
            new() { Text = "new", Copied = now.AddMinutes(-1) },
            new() { Text = "mid", Copied = now.AddMinutes(-20) },
        };
        Assert.Equal(new[] { "new", "mid", "pinned-old" }, SmartLayout.RecentClips(items, now, 30, 10).Select(i => i.Text));
        Assert.Equal(new[] { "new" }, SmartLayout.RecentClips(items, now, 30, 1).Select(i => i.Text));
        Assert.Equal(4, SmartLayout.RecentClips(items, now, 0, 10).Count);
        Assert.Empty(SmartLayout.RecentClips(items, now, 30, 0));
    }

    [Fact]
    public void SmartSettingsDefaultsAndClamp()
    {
        var s = new LedgeSettings();
        Assert.True(s.SmartBar);
        Assert.Contains("clipboard", s.PinnedSills);
        var bad = new LedgeSettings { PinnedSills = new() { "bogus", "units", "units" }, ActiveToolMinutes = 0, ClipboardVisibleMinutes = -5, MaxActiveTools = 99, ClipboardItemsOnBar = 50 };
        bad.Normalize();
        Assert.Equal(new[] { "units" }, bad.PinnedSills);
        Assert.Equal(1, bad.ActiveToolMinutes);
        Assert.Equal(0, bad.ClipboardVisibleMinutes);
        Assert.Equal(12, bad.MaxActiveTools);
        Assert.Equal(20, bad.ClipboardItemsOnBar);
    }
}
