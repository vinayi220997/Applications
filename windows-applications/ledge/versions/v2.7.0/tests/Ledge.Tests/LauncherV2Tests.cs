using Ledge.Core;

namespace Ledge.Tests;

public class LauncherV2Tests : TempDirTest
{
    LauncherStore New() => new(P("launcher.json"));

    [Fact]
    public void NewStore_HasDefaultClipboardTabGroup()
    {
        var s = New();
        var d = Assert.Single(s.TabGroups);
        Assert.True(d.IsDefault);
        Assert.Equal("Clipboard", d.Name);
        Assert.Equal(new[] { "clipboard", "deck" }, d.Tools);
        Assert.Equal("clipboard", d.CurrentTool);
    }

    [Fact]
    public void V1File_MigratesToAppGroups_AndKeepsBackup()
    {
        File.WriteAllText(P("launcher.json"), """[{"name":"Work","icon":"","items":[{"name":"np","target":"C:\\np.exe","arguments":"","kind":"App"}]}]""");
        var s = New();
        Assert.True(s.Migrated);
        var g = Assert.Single(s.Groups);
        Assert.Equal("Work", g.Name);
        Assert.False(string.IsNullOrEmpty(g.Id));
        Assert.Equal(LaunchKind.App, g.Items[0].Kind);
        Assert.True(File.Exists(P("launcher.v1.json")));
        Assert.Contains("\"version\": 2", File.ReadAllText(P("launcher.json")));
        var again = New();
        Assert.False(again.Migrated);
        Assert.Equal(g.Id, again.Groups[0].Id);
        Assert.Single(again.TabGroups);
    }

    [Fact]
    public void CorruptFile_StartsFresh()
    {
        File.WriteAllText(P("launcher.json"), "{not json");
        var s = New();
        Assert.Empty(s.Groups);
        Assert.Single(s.TabGroups);
        Assert.True(File.Exists(P("launcher.json.corrupt")));
    }

    [Fact]
    public void TabGroup_LimitedToFiveTools()
    {
        var s = New();
        var t = s.AddTabGroup("Work");
        foreach (var id in new[] { "clipboard", "deck", "units", "color", "text" }) Assert.True(s.AddTool(t, id));
        Assert.False(s.AddTool(t, "url"));
        Assert.Equal(5, t.Tools.Count);
        Assert.Throws<InvalidOperationException>(() => s.AddTabGroup("Too many", new[] { "clipboard", "deck", "units", "color", "text", "url" }));
    }

    [Fact]
    public void TabGroup_RejectsDuplicatesAndUnknownTools()
    {
        var s = New();
        var t = s.AddTabGroup("W", new[] { "units" });
        Assert.False(s.AddTool(t, "units"));
        Assert.False(s.AddTool(t, "nope"));
        Assert.Equal(new[] { "units" }, t.Tools);
    }

    [Fact]
    public void TabGroup_FileWithTooManyTools_IsTrimmedOnLoad()
    {
        File.WriteAllText(P("launcher.json"), """{"version":2,"appGroups":[],"tabGroups":[{"id":"x","name":"X","tools":["units","units","color","text","url","image","devtools","bogus"]}]}""");
        var s = New();
        var t = s.TabGroup("x")!;
        Assert.Equal(new[] { "units", "color", "text", "url", "image" }, t.Tools);
        Assert.NotNull(s.TabGroup(LauncherStore.DefaultGroupId));
    }

    [Fact]
    public void TabGroup_LastToolPersists()
    {
        var s = New();
        s.SetLastTool(s.DefaultTabGroup, "deck");
        Assert.Equal("deck", New().DefaultTabGroup.CurrentTool);
        s.SetLastTool(s.DefaultTabGroup, "units"); // not in the group: ignored
        Assert.Equal("deck", New().DefaultTabGroup.LastTool);
    }

    [Fact]
    public void DefaultGroup_CannotBeDeleted_OthersCan_ToolDataUntouched()
    {
        var s = New();
        Assert.False(s.RemoveTabGroup(s.DefaultTabGroup));
        var t = s.AddTabGroup("W", new[] { "units" });
        Assert.True(s.RemoveTabGroup(t));
        Assert.Single(New().TabGroups);
    }

    [Fact]
    public void RemoveTool_MovesLastTool()
    {
        var s = New();
        var d = s.DefaultTabGroup;
        s.SetLastTool(d, "deck");
        s.RemoveTool(d, "deck");
        Assert.Equal("clipboard", d.CurrentTool);
        s.RemoveTool(d, "clipboard");
        Assert.Equal("", d.CurrentTool);
    }

    [Fact]
    public void Reorder_Duplicate_Rename()
    {
        var s = New();
        var a = s.AddTabGroup("A", new[] { "units", "color" });
        s.MoveTool(a, "color", -1);
        Assert.Equal(new[] { "color", "units" }, a.Tools);
        var c = s.Duplicate(a);
        Assert.Equal("A copy", c.Name);
        Assert.NotEqual(a.Id, c.Id);
        Assert.Equal(a.Tools, c.Tools);
        s.Move(c, -10);
        Assert.Equal(c, s.TabGroups[0]);
        s.Rename(c, "Design");
        s.SetIcon(c, "Palette");
        var r = New().TabGroup(c.Id)!;
        Assert.Equal("Design", r.Name);
        Assert.Equal("Palette", r.Icon);
    }

    [Fact]
    public void AppGroup_ToolsAndDedupedOpenAll()
    {
        var s = New();
        var g = s.AddGroup("Morning");
        s.AddItem(g, LaunchItem.ForTool("calendar", "Calendar"));
        s.AddItem(g, LaunchItem.ForTool("calendar", "Calendar"));
        s.AddItem(g, "https://example.com");
        g.Items.Add(new LaunchItem { Kind = LaunchKind.Url, Target = "HTTPS://example.com", Name = "dup" });
        Assert.Equal(3, g.Items.Count);
        Assert.Equal(2, LauncherStore.ToOpen(g).Count);
        var d = s.Duplicate(g);
        Assert.Equal("Morning copy", d.Name);
        Assert.Equal(3, d.Items.Count);
        s.MoveItem(d, d.Items[2], -2);
        Assert.Equal("dup", d.Items[0].Name);
        Assert.Equal(LaunchKind.Tool, New().Groups[0].Items[0].Kind);
    }

    [Fact]
    public void GroupsWith_FindsTool()
    {
        var s = New();
        Assert.Equal(LauncherStore.DefaultGroupId, s.GroupsWith("deck").Single().Id);
        Assert.Empty(s.GroupsWith("units"));
    }
}

public class TabSettingsMigrationTests
{
    [Fact]
    public void OldFixedTabs_BecomeClipboardGroup()
    {
        var s = new LedgeSettings { TabsVersion = 1, ExpandedTabs = new() { "units", "deck", "color" }, ExpandedActive = "deck" };
        s.Normalize();
        Assert.Equal(new[] { "group:clipboard", "units", "color" }, s.ExpandedTabs);
        Assert.Equal("group:clipboard", s.ExpandedActive);
        Assert.Equal(2, s.TabsVersion);
    }

    [Fact]
    public void FreshSettings_OpenClipboardGroup()
    {
        var s = new LedgeSettings();
        s.Normalize();
        Assert.Equal(new[] { "group:clipboard" }, s.ExpandedTabs);
        Assert.Equal("group:clipboard", s.ExpandedActive);
    }

    [Fact]
    public void V2_KeepsClosedClipboardGroupClosed()
    {
        var s = new LedgeSettings { TabsVersion = 2, ExpandedTabs = new() { "units", "group:abc", "bogus" }, ExpandedActive = "group:abc" };
        s.Normalize();
        Assert.Equal(new[] { "units", "group:abc" }, s.ExpandedTabs);
        Assert.Equal("group:abc", s.ExpandedActive);
        s.ExpandedTabs.Clear(); s.Normalize();
        Assert.Equal("", s.ExpandedActive);
    }
}
