using Ledge.Core;

namespace Ledge.Tests;

public class BarSectionTests
{
    static IEnumerable<BarSectionLayout> AllLayouts() =>
        from p in Enum.GetValues<SectionPosition>() from w in Enum.GetValues<SectionWidth>() select new BarSectionLayout { Position = p, Width = w };

    public static IEnumerable<object[]> Lengths() => new[]
    {
        new object[] { 1600.0, 400.0, 120.0 },   // plenty of room
        new object[] { 1600.0, 2400.0, 120.0 },  // too many tools
        new object[] { 300.0, 800.0, 200.0 },    // both too long
        new object[] { 300.0, 290.0, 290.0 },
        new object[] { 900.0, 0.0, 120.0 },      // empty tools section
        new object[] { 60.0, 500.0, 500.0 },     // tiny bar
    };

    [Theory, MemberData(nameof(Lengths))]
    public void Sections_never_overlap_or_leave_the_bar(double length, double tools, double info)
    {
        foreach (var a in AllLayouts())
            foreach (var b in AllLayouts())
            {
                var slots = BarSectionMath.Layout(length, new[] { tools, info }, new[] { a, b });
                Assert.False(BarSectionMath.Bad(slots, length), $"{a.Position}/{a.Width} + {b.Position}/{b.Width} at {length}: {string.Join(", ", slots)}");
                // nothing disappears: a non-empty section keeps some room
                if (info > 0) Assert.True(slots[1].Size >= Math.Min(info, Math.Min(40, length / 2)) - 0.5, $"info vanished {a.Position}/{a.Width} + {b.Position}/{b.Width}");
                if (tools > 0) Assert.True(slots[0].Size >= Math.Min(tools, Math.Min(40, length / 2)) - 0.5, $"tools vanished {a.Position}/{a.Width} + {b.Position}/{b.Width}");
                if (tools + info <= length)
                {
                    Assert.True(slots[0].Size >= tools - 0.5 && slots[1].Size >= info - 0.5, "a section that fits was cut");
                    if (a.Width == SectionWidth.Fill || b.Width == SectionWidth.Fill) Assert.Equal(length, slots[0].Size + slots[1].Size, 3);
                }
            }
    }

    [Fact]
    public void Positions_place_sections_where_asked()
    {
        BarSectionLayout L(SectionPosition p) => new() { Position = p };
        var s = BarSectionMath.Layout(1000, new[] { 200.0, 100.0 }, new[] { L(SectionPosition.Left), L(SectionPosition.Right) });
        Assert.Equal(0, s[0].Start); Assert.Equal(900, s[1].Start);
        s = BarSectionMath.Layout(1000, new[] { 200.0, 100.0 }, new[] { L(SectionPosition.Center), L(SectionPosition.Right) });
        Assert.Equal(400, s[0].Start);
        s = BarSectionMath.Layout(1000, new[] { 200.0, 100.0 }, new[] { L(SectionPosition.Right), L(SectionPosition.Right) });
        Assert.Equal(700, s[0].Start); Assert.Equal(900, s[1].Start);
        s = BarSectionMath.Layout(1000, new[] { 200.0, 100.0 }, new[] { L(SectionPosition.Center), L(SectionPosition.Center) });
        Assert.Equal(350, s[0].Start); Assert.Equal(550, s[1].Start);
        // centre is pushed aside rather than covering a long left section
        s = BarSectionMath.Layout(1000, new[] { 300.0, 600.0 }, new[] { L(SectionPosition.Center), L(SectionPosition.Left) });
        Assert.Equal(600, s[0].Start);
        // too many tools: the date keeps its full length, tools get the rest and scroll
        s = BarSectionMath.Layout(1000, new[] { 3000.0, 150.0 }, new[] { L(SectionPosition.Left), L(SectionPosition.Right) });
        Assert.Equal(850, s[0].Size); Assert.Equal(150, s[1].Size);
    }

    [Fact]
    public void Center_tools_setting_moves_into_the_tools_section()
    {
        var path = Path.Combine(Path.GetTempPath(), "ledge-sections-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{\"centerTools\": true, \"knownSills\": [], \"layoutVersion\": 2}");
            var s = LedgeSettings.Load(path);
            Assert.Equal(SectionPosition.Center, s.ToolsSection.Position);
            Assert.Equal(SectionPosition.Right, s.InfoSection.Position);
            Assert.False(s.CenterTools);
            s.Spaces.Add(new BarSpace { Name = "  ", Tools = new() { "clipboard", "nope", "clipboard" } });
            s.ActiveSpace = "missing";
            s.Normalize();
            Assert.Equal("Space", s.Spaces[0].Name);
            Assert.Equal(new[] { "clipboard" }, s.Spaces[0].Tools);
            Assert.Equal("", s.ActiveSpace);
            s.ActiveSpace = s.Spaces[0].Id;
            Assert.True(s.IsKept("clipboard"));
            Assert.False(s.IsKept("calendar"));
        }
        finally { File.Delete(path); }
    }
}
