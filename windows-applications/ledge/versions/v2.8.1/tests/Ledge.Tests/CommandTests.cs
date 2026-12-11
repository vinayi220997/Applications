using Ledge.Core;

namespace Ledge.Tests;

public class KeyChordTests
{
    [Fact]
    public void CtrlShiftT()
    {
        var c = KeyChord.Parse("Ctrl+Shift+T")!;
        Assert.Equal(new ushort[] { KeyChord.VkControl, KeyChord.VkShift }, c.Modifiers);
        Assert.Equal((ushort)'T', c.Key);
    }

    [Fact]
    public void CtrlPlus_UsesPlusKey()
    {
        var c = KeyChord.Parse("Ctrl++")!;
        Assert.Equal(new ushort[] { KeyChord.VkControl }, c.Modifiers);
        Assert.Equal((ushort)0xBB, c.Key);
    }

    [Theory]
    [InlineData("F5", 0x74)]
    [InlineData("f12", 0x7B)]
    [InlineData("F24", 0x87)]
    [InlineData("Enter", 0x0D)]
    [InlineData("Esc", 0x1B)]
    [InlineData("Ctrl+Space", 0x20)]
    [InlineData("Ctrl+Left", 0x25)]
    [InlineData("Alt+Tab", 0x09)]
    [InlineData("Ctrl+0", 0x30)]
    [InlineData("Ctrl+9", 0x39)]
    [InlineData("Ctrl+a", 0x41)]
    [InlineData("Ctrl+Plus", 0xBB)]
    [InlineData("Ctrl+-", 0xBD)]
    [InlineData("Ctrl+,", 0xBC)]
    [InlineData("VolumeUp", 0xAF)]
    [InlineData("PlayPause", 0xB3)]
    [InlineData("PrintScreen", 0x2C)]
    public void Keys(string text, int vk) => Assert.Equal((ushort)vk, KeyChord.Parse(text)!.Key);

    [Fact]
    public void AllModifierAliases()
    {
        var c = KeyChord.Parse("Control+Alt+Shift+Windows+X")!;
        Assert.Equal(new ushort[] { KeyChord.VkControl, KeyChord.VkAlt, KeyChord.VkShift, KeyChord.VkWin }, c.Modifiers);
        Assert.Equal(new ushort[] { KeyChord.VkWin }, KeyChord.Parse("Win+D")!.Modifiers);
    }

    [Fact]
    public void NoModifiers_IsAllowed() => Assert.Empty(KeyChord.Parse("F5")!.Modifiers);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ctrl")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+Foo")]
    [InlineData("A+B")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+F0")]
    public void Invalid_ReturnsNull(string text) => Assert.Null(KeyChord.Parse(text));
}

public class CommandStoreTests : TempDirTest
{
    CommandStore New() => new(P("commands.json"));

    [Fact]
    public void Add_Valid_Persists()
    {
        var s = New();
        s.Add(new CustomCommand { Name = "Terminal", Kind = CommandKind.KeyboardShortcut, Value = "Ctrl+Shift+T" });
        s.Add(new CustomCommand { Name = "Site", Kind = CommandKind.OpenTarget, Value = "https://example.com", OnlyForProcess = "code.exe" });
        var s2 = New();
        Assert.Equal(2, s2.Commands.Count);
        Assert.Equal(CommandKind.OpenTarget, s2.Commands[1].Kind);
        Assert.Equal("code.exe", s2.Commands[1].OnlyForProcess);
    }

    [Theory]
    [InlineData("", "x")]
    [InlineData("  ", "x")]
    [InlineData("n", "")]
    [InlineData("n", "   ")]
    public void Add_RequiresNameAndValue(string name, string value) =>
        Assert.Throws<ArgumentException>(() => New().Add(new CustomCommand { Name = name, Value = value, Kind = CommandKind.PowerShell }));

    [Fact]
    public void Add_InvalidShortcut_Throws() =>
        Assert.Throws<ArgumentException>(() => New().Add(new CustomCommand { Name = "n", Kind = CommandKind.KeyboardShortcut, Value = "Ctrl+Nope" }));

    [Fact]
    public void Add_NonShortcut_ValueNotValidatedAsChord() =>
        New().Add(new CustomCommand { Name = "n", Kind = CommandKind.PowerShell, Value = "Ctrl+Nope" });

    [Fact]
    public void Remove_Works()
    {
        var s = New();
        var c = new CustomCommand { Name = "n", Kind = CommandKind.PowerShell, Value = "ls" };
        s.Add(c); s.Remove(c);
        Assert.Empty(s.Commands);
        Assert.Empty(New().Commands);
    }

    [Fact]
    public void VisibleFor_FiltersByProcess()
    {
        var s = New();
        s.Add(new CustomCommand { Name = "all", Kind = CommandKind.PowerShell, Value = "a" });
        s.Add(new CustomCommand { Name = "code", Kind = CommandKind.PowerShell, Value = "b", OnlyForProcess = "code.exe" });
        s.Add(new CustomCommand { Name = "blank", Kind = CommandKind.PowerShell, Value = "c", OnlyForProcess = "  " });
        Assert.Equal(new[] { "all", "blank" }, s.VisibleFor(null).Select(c => c.Name));
        Assert.Equal(new[] { "all", "code", "blank" }, s.VisibleFor("/usr/bin/CODE.EXE").Select(c => c.Name));
        Assert.Equal(new[] { "all", "blank" }, s.VisibleFor("notepad.exe").Select(c => c.Name));
    }

    [Fact]
    public void Changed_Raised()
    {
        var s = New();
        var n = 0;
        s.Changed += () => n++;
        var c = new CustomCommand { Name = "n", Kind = CommandKind.PowerShell, Value = "ls" };
        s.Add(c); s.Remove(c);
        Assert.Equal(2, n);
    }
}
