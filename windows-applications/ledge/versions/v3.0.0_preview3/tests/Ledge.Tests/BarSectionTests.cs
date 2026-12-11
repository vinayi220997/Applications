using Ledge.Core;

namespace Ledge.Tests;

public class BarRowTests
{
    public static IEnumerable<object[]> Cases() => new[]
    {
        new object[] { 1600.0, 150.0, 36.0, new[] { 400.0, 120.0 } },
        new object[] { 1600.0, 150.0, 36.0, new[] { 2400.0, 120.0 } },
        new object[] { 1600.0, 150.0, 36.0, new[] { 300.0, 900.0, 800.0, 140.0 } },
        new object[] { 900.0, 40.0, 36.0, new[] { 1500.0 } },
        new object[] { 300.0, 150.0, 36.0, new[] { 400.0, 400.0 } },
        new object[] { 1600.0, 0.0, 0.0, new[] { 0.0, 120.0 } },
        new object[] { 100.0, 150.0, 36.0, new[] { 400.0 } },
    };

    [Theory, MemberData(nameof(Cases))]
    public void Parts_never_overlap_or_leave_the_bar(double length, double start, double end, double[] spaces)
    {
        var n = spaces.Length;
        foreach (var pos in Enum.GetValues<SectionPosition>())
            for (var mask = 0; mask < 1 << n; mask++)
            {
                var fill = Enumerable.Range(0, n).Select(i => (mask >> i & 1) == 1).ToArray();
                var s = BarRowMath.Layout(length, start, end, spaces, fill, pos);
                var what = $"{pos} fill={string.Join("", fill.Select(f => f ? 'F' : 'H'))} at {length}: {string.Join(", ", s)}";
                Assert.False(BarRowMath.Bad(s, length), what);
                // profile space and More keep their length whenever the bar has room for them
                if (start + end <= length) { Assert.Equal(start, s[0].Size, 3); Assert.Equal(end, s[^1].Size, 3); }
                // More always ends the bar
                if (end > 0 && start + end <= length) Assert.Equal(length, s[^1].End, 3);
                // nothing disappears while there is room: every non-empty space keeps some length
                var avail = length - start - end;
                if (avail >= 40 * n)
                    for (var i = 0; i < n; i++)
                        if (spaces[i] > 0) Assert.True(s[i + 1].Size >= Math.Min(spaces[i], 40) - 0.5, "space vanished: " + what);
                // spaces that fit are whole; Fill takes the free room
                if (spaces.Sum() <= avail)
                {
                    for (var i = 0; i < n; i++) Assert.True(s[i + 1].Size >= spaces[i] - 0.5, "cut: " + what);
                    if (fill.Any(f => f)) Assert.Equal(avail, s.Skip(1).Take(n).Sum(x => x.Size), 3);
                }
                // order: profile space, then the spaces in order
                for (var i = 0; i <= n; i++) Assert.True(s[i].End <= s[i + 1].Start + 0.5 || s[i + 1].Size == 0 || s[i].Size == 0, "order: " + what);
            }
    }

    [Fact]
    public void Panel_position_moves_the_row_and_More_stays_last()
    {
        var hug = new[] { false, false };
        var l = BarRowMath.Layout(1000, 100, 30, new[] { 200.0, 100.0 }, hug, SectionPosition.Left);
        Assert.Equal(0, l[0].Start); Assert.Equal(100, l[1].Start); Assert.Equal(300, l[2].Start); Assert.Equal(970, l[3].Start);
        var c = BarRowMath.Layout(1000, 100, 30, new[] { 200.0, 100.0 }, hug, SectionPosition.Center);
        Assert.Equal((970 - 400) / 2.0, c[0].Start); Assert.Equal(970, c[3].Start);
        var r = BarRowMath.Layout(1000, 100, 30, new[] { 200.0, 100.0 }, hug, SectionPosition.Right);
        Assert.Equal(970, r[2].End); Assert.Equal(970, r[3].Start);
        // a Fill space takes the room; position no longer matters
        var f = BarRowMath.Layout(1000, 100, 30, new[] { 200.0, 100.0 }, new[] { true, false }, SectionPosition.Right);
        Assert.Equal(0, f[0].Start); Assert.Equal(770, f[1].Size); Assert.Equal(970, f[2].End);
        // too many tools: the date keeps its length, the tools space scrolls in what is left
        var o = BarRowMath.Layout(1000, 100, 30, new[] { 3000.0, 150.0 }, hug, SectionPosition.Center);
        Assert.Equal(0, o[0].Start); Assert.Equal(720, o[1].Size); Assert.Equal(150, o[2].Size);
    }

    static LedgeSettings Load(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), "ledge-profiles-" + Guid.NewGuid().ToString("N") + ".json");
        try { File.WriteAllText(path, json); return LedgeSettings.Load(path); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Old_bars_become_the_default_profile()
    {
        // 2.6: centred tools, smart bar with kept tools
        var s = Load("{\"centerTools\": true, \"smartBar\": true, \"pinnedSills\": [\"clipboard\",\"launcher\",\"calendar\"], \"knownSills\": [], \"layoutVersion\": 2}");
        var p = Assert.Single(s.Profiles);
        Assert.Equal(p.Id, s.ActiveProfile);
        Assert.Equal(2, p.Spaces.Count);
        Assert.Equal(SectionWidth.Fill, p.Spaces[0].Width);
        Assert.Equal(SectionPosition.Center, p.Spaces[0].Align);
        Assert.Equal(new[] { "alltools", "clipboard", "launcher" }, p.Spaces[0].Items);
        Assert.Equal(new[] { "calendar" }, p.Spaces[1].Items);
        Assert.False(s.CenterTools);
        // 2.7: spaces become profiles, the active one stays active
        s = Load("{\"sectionsVersion\": 1, \"toolsSection\": {\"position\": 2, \"width\": 0}, \"spaces\": [{\"id\": \"abc\", \"name\": \"Writing\", \"tools\": [\"text\", \"clipboard\"]}], \"activeSpace\": \"abc\", \"knownSills\": [], \"layoutVersion\": 2}");
        Assert.Equal(2, s.Profiles.Count);
        Assert.Equal("Writing", s.CurrentProfile.Name);
        Assert.Equal(new[] { "alltools", "text", "clipboard" }, s.CurrentProfile.Spaces[0].Items);
        Assert.Equal(SectionPosition.Right, s.CurrentProfile.Spaces[0].Align);
        Assert.Null(s.Spaces);
    }

    [Fact]
    public void One_tool_per_profile_is_enforced_and_can_be_turned_off()
    {
        var s = new LedgeSettings();
        var p = s.CurrentProfile;
        p.Spaces.Add(new BarSpaceDef { Name = "More", Items = { "clipboard", "alltools", "nope" } });
        p.Spaces[0].Items.Add("clipboard");
        s.Normalize();
        Assert.Equal(1, s.CurrentProfile.AllItems.Count(i => i == "clipboard"));
        Assert.Equal(1, s.CurrentProfile.AllItems.Count(i => i == "alltools"));
        Assert.DoesNotContain("nope", s.CurrentProfile.AllItems);
        s.OneToolPerProfile = false;
        s.CurrentProfile.Spaces[1].Items.Add("clipboard");
        s.Normalize();
        Assert.Equal(2, s.CurrentProfile.AllItems.Count(i => i == "clipboard"));
        Assert.Equal(1, s.CurrentProfile.AllItems.Count(i => i == "alltools"));
        Assert.True(s.IsKept("clipboard"));
    }
}
