using Ledge.Core;

namespace Ledge.Tests;

/// <summary>3.0: reordering tools inside and between spaces (B3), one switch migration flags (P3), All tools as a space item (P5).</summary>
public class V3SpacesTests
{
    static BarProfile Two() => new()
    {
        Spaces =
        {
            new BarSpaceDef { Name = "A", Items = { "alltools", "clipboard", "launcher", "media" } },
            new BarSpaceDef { Name = "B", Items = { "calendar" } },
        },
    };

    [Fact]
    public void Move_to_first_place_inside_a_space()
    {
        var p = Two(); var a = p.Spaces[0];
        Assert.True(p.MoveItem("media", a, a, 0));
        Assert.Equal(new[] { "media", "alltools", "clipboard", "launcher" }, a.Items);
    }

    [Fact]
    public void Move_down_inside_a_space_counts_the_lifted_tool()
    {
        var p = Two(); var a = p.Spaces[0];
        Assert.True(p.MoveItem("clipboard", a, a, 3));   // drop before "media"
        Assert.Equal(new[] { "alltools", "launcher", "clipboard", "media" }, a.Items);
        Assert.True(p.MoveItem("alltools", a, a, 99));    // past the end = last
        Assert.Equal("alltools", a.Items[^1]);
    }

    [Fact]
    public void Dropping_on_its_own_place_changes_nothing()
    {
        var p = Two(); var a = p.Spaces[0];
        Assert.False(p.MoveItem("launcher", a, a, 2));
        Assert.False(p.MoveItem("launcher", a, a, 3));
        Assert.Equal(new[] { "alltools", "clipboard", "launcher", "media" }, a.Items);
    }

    [Fact]
    public void Move_between_spaces()
    {
        var p = Two(); var a = p.Spaces[0]; var b = p.Spaces[1];
        Assert.True(p.MoveItem("launcher", a, b, 0));
        Assert.Equal(new[] { "launcher", "calendar" }, b.Items);
        Assert.DoesNotContain("launcher", a.Items);
    }

    [Fact]
    public void Move_into_a_space_that_already_has_it_keeps_one_copy()
    {
        var p = Two(); var a = p.Spaces[0]; var b = p.Spaces[1];
        b.Items.Add("media");
        Assert.True(p.MoveItem("media", a, b, 0));
        Assert.Single(p.AllItems.Where(i => i == "media"));
    }

    [Fact]
    public void Move_from_a_space_of_another_profile_is_refused()
    {
        var p = Two(); var other = new BarSpaceDef { Items = { "url" } };
        Assert.False(p.MoveItem("url", other, p.Spaces[0], 0));
        Assert.Single(other.Items);
    }

    [Fact]
    public void Order_is_saved_and_kept_after_restart()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ledge-v3-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "settings.json");
            var s = new LedgeSettings();
            s.Normalize();
            var main = s.CurrentProfile.MainSpace!;
            var last = main.Items[^1];
            s.CurrentProfile.MoveItem(last, main, main, 0);
            s.Save(path);
            var back = LedgeSettings.Load(path);
            Assert.Equal(last, back.CurrentProfile.MainSpace!.Items[0]);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Hidden_all_tools_button_becomes_a_space_item_once()
    {
        var s = new LedgeSettings();
        s.Normalize();
        Assert.Contains("alltools", s.CurrentProfile.AllItems);
        s.ShowToolsButton = false;
        s.Normalize();
        Assert.DoesNotContain("alltools", s.CurrentProfile.AllItems);
        Assert.True(s.ShowToolsButton);
    }

    [Fact]
    public void Pinned_and_smart_per_space()
    {
        var p = Two(); var a = p.Spaces[0]; var b = p.Spaces[1];
        Assert.True(a.IsPinned("clipboard"));            // tools from before 3.0 stay Pinned
        a.Set("clipboard", pinned: false);
        Assert.True(a.IsSmart("clipboard")); Assert.False(a.IsPinned("clipboard"));
        Assert.Equal(1, a.Items.Count(x => x == "clipboard"));   // keeps its place
        a.Set("alltools", pinned: false);
        Assert.False(a.IsSmart("alltools"));            // the All tools button is never Smart
        Assert.True(p.MoveItem("clipboard", a, b, 0));
        Assert.True(b.IsSmart("clipboard")); Assert.DoesNotContain("clipboard", a.Smart);   // Smart moves with the tool
        b.Remove("clipboard");
        Assert.DoesNotContain("clipboard", b.Items); Assert.DoesNotContain("clipboard", b.Smart);
    }

    [Fact]
    public void Smart_list_is_cleaned_on_load()
    {
        var s = new LedgeSettings();
        s.Profiles.Add(new BarProfile { Spaces = { new BarSpaceDef { Items = { "clipboard" }, Smart = { "clipboard", "launcher", "alltools" } } } });
        s.Normalize();
        var sp = s.Profiles[^1].Spaces[0];
        Assert.Equal(new[] { "clipboard" }, sp.Smart);
    }
}
