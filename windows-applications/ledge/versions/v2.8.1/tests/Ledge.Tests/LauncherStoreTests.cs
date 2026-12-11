using Ledge.Core;

namespace Ledge.Tests;

public class LauncherStoreTests : TempDirTest
{
    LauncherStore New() => new(P("launcher.json"));

    [Fact]
    public void FromTarget_Url()
    {
        var i = LaunchItem.FromTarget("  https://www.example.com/path  ");
        Assert.Equal(LaunchKind.Url, i.Kind);
        Assert.Equal("example.com", i.Name);
        Assert.Equal("https://www.example.com/path", i.Target);
    }

    [Theory]
    [InlineData("/opt/tools/app.exe", "app")]
    [InlineData("/x/Shortcut.lnk", "Shortcut")]
    [InlineData("/x/run.bat", "run")]
    [InlineData("/x/run.cmd", "run")]
    [InlineData("/x/site.url", "site")]
    [InlineData("/x/pkg.appref-ms", "pkg")]
    public void FromTarget_App(string target, string name)
    {
        var i = LaunchItem.FromTarget(target);
        Assert.Equal(LaunchKind.App, i.Kind);
        Assert.Equal(name, i.Name);
    }

    [Fact]
    public void FromTarget_File_StripsQuotes()
    {
        var i = LaunchItem.FromTarget("\"/x/notes.txt\"");
        Assert.Equal(LaunchKind.File, i.Kind);
        Assert.Equal("notes", i.Name);
        Assert.Equal("/x/notes.txt", i.Target);
    }

    [Fact]
    public void FromTarget_ExistingDirectory_IsFolder()
    {
        var d = P("my folder");
        Directory.CreateDirectory(d);
        var i = LaunchItem.FromTarget(d);
        Assert.Equal(LaunchKind.Folder, i.Kind);
        Assert.Equal("my folder", i.Name);
    }

    [Fact]
    public void FromTarget_TrailingSlash_IsFolder()
    {
        var i = LaunchItem.FromTarget("/not/there/docs/");
        Assert.Equal(LaunchKind.Folder, i.Kind);
        Assert.Equal("docs", i.Name);
    }

    [Fact]
    public void AddGroup_UniqueNames()
    {
        var s = New();
        Assert.Equal("Work", s.AddGroup("Work").Name);
        Assert.Equal("Work 2", s.AddGroup("Work").Name);
        Assert.Equal("Work 3", s.AddGroup(" Work ").Name);
        Assert.Equal("Group", s.AddGroup("  ").Name);
        Assert.Equal("Group 2", s.AddGroup("").Name);
    }

    [Fact]
    public void AddItem_NoDuplicateTargets_CaseInsensitive()
    {
        var s = New();
        var g = s.AddGroup("G");
        s.AddItem(g, "/x/App.exe");
        s.AddItem(g, "/x/app.EXE");
        s.AddItem(g, "https://example.com");
        Assert.Equal(2, g.Items.Count);
    }

    [Fact]
    public void RemoveItemAndGroup()
    {
        var s = New();
        var g = s.AddGroup("G");
        var i = s.AddItem(g, "/x/a.exe");
        s.RemoveItem(g, i);
        Assert.Empty(g.Items);
        s.RemoveGroup(g);
        Assert.Empty(s.Groups);
    }

    [Fact]
    public void Rename_IgnoresBlank()
    {
        var s = New();
        var g = s.AddGroup("G");
        s.Rename(g, "  New  ");
        Assert.Equal("New", g.Name);
        s.Rename(g, "  ");
        Assert.Equal("New", g.Name);
    }

    [Fact]
    public void Move_ShiftsAndClamps()
    {
        var s = New();
        var a = s.AddGroup("A"); var b = s.AddGroup("B"); var c = s.AddGroup("C");
        s.Move(c, -1);
        Assert.Equal(new[] { "A", "C", "B" }, s.Groups.Select(g => g.Name));
        s.Move(c, -10);
        Assert.Equal(new[] { "C", "A", "B" }, s.Groups.Select(g => g.Name));
        s.Move(a, +10);
        Assert.Equal(new[] { "C", "B", "A" }, s.Groups.Select(g => g.Name));
        s.Move(new LaunchGroup(), 1); // not in list: no-op
        Assert.Equal(3, s.Groups.Count);
        Assert.NotNull(b);
    }

    [Fact]
    public void Persistence_Reloads()
    {
        var s = New();
        var g = s.AddGroup("G");
        s.AddItem(g, "https://example.com");
        var s2 = New();
        Assert.Single(s2.Groups);
        Assert.Equal("G", s2.Groups[0].Name);
        Assert.Equal(LaunchKind.Url, s2.Groups[0].Items[0].Kind);
    }

    [Fact]
    public void Changed_Raised()
    {
        var s = New();
        var n = 0;
        s.Changed += () => n++;
        var g = s.AddGroup("G");
        s.AddItem(g, "/x/a.exe");
        Assert.Equal(2, n);
    }
}
