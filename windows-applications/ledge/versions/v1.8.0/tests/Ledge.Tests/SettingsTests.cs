using Ledge.Core;

namespace Ledge.Tests;

public class SettingsTests : TempDirTest
{
    [Fact]
    public void Defaults_AreSensible()
    {
        var s = new LedgeSettings();
        Assert.Equal(DockEdge.Bottom, s.Edge);
        Assert.Equal(30, s.Thickness);
        Assert.Equal(LedgeSettings.AllSills.Length, s.EnabledSills.Count);
        Assert.Equal("USD", s.BaseCurrency);
    }

    [Fact]
    public void Normalize_ClampsNumbers()
    {
        var s = new LedgeSettings
        {
            Thickness = 5, ClipboardLimit = 1, MonitorIndex = -3, PomodoroWorkMinutes = 0,
            PomodoroShortBreakMinutes = 999, PomodoroLongBreakMinutes = 999, PomodoroRoundsBeforeLongBreak = 99,
        };
        s.Normalize();
        Assert.Equal(26, s.Thickness);
        Assert.Equal(10, s.ClipboardLimit);
        Assert.Equal(0, s.MonitorIndex);
        Assert.Equal(1, s.PomodoroWorkMinutes);
        Assert.Equal(60, s.PomodoroShortBreakMinutes);
        Assert.Equal(120, s.PomodoroLongBreakMinutes);
        Assert.Equal(12, s.PomodoroRoundsBeforeLongBreak);
    }

    [Fact]
    public void Normalize_ClampsUpperBounds()
    {
        var s = new LedgeSettings { Thickness = 500, ClipboardLimit = 99999, PomodoroWorkMinutes = 1000, PomodoroRoundsBeforeLongBreak = 0 };
        s.Normalize();
        Assert.Equal(96, s.Thickness);
        Assert.Equal(1000, s.ClipboardLimit);
        Assert.Equal(180, s.PomodoroWorkMinutes);
        Assert.Equal(1, s.PomodoroRoundsBeforeLongBreak);
    }

    [Fact]
    public void Normalize_FiltersUnknownAndDuplicateSills()
    {
        var s = new LedgeSettings { EnabledSills = new() { "clipboard", "bogus", "clipboard", "text" } };
        s.Normalize();
        Assert.Equal(new[] { "clipboard", "text" }, s.EnabledSills);
    }

    [Fact]
    public void Normalize_FixesBlankHotkeyAndCurrency()
    {
        var s = new LedgeSettings { ToggleHotkey = "  ", BaseCurrency = "eur" };
        s.Normalize();
        Assert.Equal("Ctrl+Alt+Space", s.ToggleHotkey);
        Assert.Equal("EUR", s.BaseCurrency);
        s.BaseCurrency = "";
        s.Normalize();
        Assert.Equal("USD", s.BaseCurrency);
    }

    [Fact]
    public void SaveLoad_RoundTrips()
    {
        var path = P("s.json");
        var s = new LedgeSettings { Edge = DockEdge.Left, Theme = ThemeMode.Dark, Thickness = 60, BaseCurrency = "INR", EnabledSills = new() { "text", "url" }, AiModel = "m1" };
        s.Save(path);
        var l = LedgeSettings.Load(path);
        Assert.Equal(DockEdge.Left, l.Edge);
        Assert.Equal(ThemeMode.Dark, l.Theme);
        Assert.Equal(60, l.Thickness);
        Assert.Equal("INR", l.BaseCurrency);
        Assert.Equal(new[] { "text", "url" }, l.EnabledSills);
        Assert.Equal("m1", l.AiModel);
    }

    [Fact]
    public void Save_WritesEnumsAsStrings()
    {
        var path = P("s.json");
        new LedgeSettings { Edge = DockEdge.Top }.Save(path);
        Assert.Contains("\"Top\"", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var l = LedgeSettings.Load(P("nope.json"));
        Assert.Equal(30, l.Thickness);
    }

    [Fact]
    public void Load_CorruptFile_ReturnsDefaultsAndKeepsCopy()
    {
        var path = P("s.json");
        File.WriteAllText(path, "{ this is not json");
        var l = LedgeSettings.Load(path);
        Assert.Equal(30, l.Thickness);
        Assert.True(File.Exists(path + ".corrupt"));
        Assert.Equal("{ this is not json", File.ReadAllText(path + ".corrupt"));
    }

    [Fact]
    public void Load_OutOfRangeValuesAreNormalized()
    {
        var path = P("s.json");
        File.WriteAllText(path, "{\"thickness\": 1000, \"clipboardLimit\": 0, \"baseCurrency\": \"gbp\"}");
        var l = LedgeSettings.Load(path);
        Assert.Equal(96, l.Thickness);
        Assert.Equal(10, l.ClipboardLimit);
        Assert.Equal("GBP", l.BaseCurrency);
    }

    [Fact]
    public void Load_NullEnabledSills_DoesNotCrash()
    {
        var path = P("s.json");
        File.WriteAllText(path, "{\"enabledSills\": null}");
        var l = LedgeSettings.Load(path);
        Assert.NotNull(l.EnabledSills);
    }

    [Fact]
    public void Load_JsonNull_ReturnsDefaults()
    {
        var path = P("s.json");
        File.WriteAllText(path, "null");
        Assert.Equal(30, LedgeSettings.Load(path).Thickness);
    }

    [Fact]
    public void Load_UnknownEnumValue_FallsBackToDefaults()
    {
        var path = P("s.json");
        File.WriteAllText(path, "{\"edge\": \"Diagonal\"}");
        var l = LedgeSettings.Load(path);
        Assert.Equal(DockEdge.Bottom, l.Edge);
    }

    [Fact]
    public void Save_CreatesMissingDirectory()
    {
        var path = Path.Combine(Dir, "a", "b", "s.json");
        new LedgeSettings().Save(path);
        Assert.True(File.Exists(path));
    }
}

[Collection("env")]
public class AppPathsTests : TempDirTest
{
    [Fact]
    public void DataDir_HonoursEnvironmentOverride()
    {
        var old = Environment.GetEnvironmentVariable("LEDGE_DATA_DIR");
        try
        {
            var target = P("data");
            Environment.SetEnvironmentVariable("LEDGE_DATA_DIR", target);
            Assert.Equal(target, AppPaths.DataDir);
            Assert.True(Directory.Exists(target));
            Assert.Equal(Path.Combine(target, "x.json"), AppPaths.File("x.json"));
            Assert.Equal(Path.Combine(target, "settings.json"), LedgeSettings.DefaultPath);
            new LedgeSettings { Thickness = 70 }.Save();
            Assert.Equal(70, LedgeSettings.Load().Thickness);
        }
        finally { Environment.SetEnvironmentVariable("LEDGE_DATA_DIR", old); }
    }
}

public class HotkeyParserTests
{
    [Fact]
    public void Parses_DefaultHotkey()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+Space", out var m, out var vk));
        Assert.Equal(HotkeyParser.ModControl | HotkeyParser.ModAlt, m);
        Assert.Equal(0x20u, vk);
    }

    [Theory]
    [InlineData("Win+Shift+F5", HotkeyParser.ModWin | HotkeyParser.ModShift, 0x74u)]
    [InlineData("ctrl+a", HotkeyParser.ModControl, (uint)'A')]
    [InlineData("Control+1", HotkeyParser.ModControl, (uint)'1')]
    [InlineData("Windows+Space", HotkeyParser.ModWin, 0x20u)]
    [InlineData("Alt+`", HotkeyParser.ModAlt, 0xC0u)]
    [InlineData("Alt+Backtick", HotkeyParser.ModAlt, 0xC0u)]
    [InlineData("Ctrl+F24", HotkeyParser.ModControl, 0x87u)]
    [InlineData(" Ctrl + Shift + Z ", HotkeyParser.ModControl | HotkeyParser.ModShift, (uint)'Z')]
    public void Parses_Valid(string text, uint mods, uint key)
    {
        Assert.True(HotkeyParser.TryParse(text, out var m, out var vk));
        Assert.Equal(mods, m);
        Assert.Equal(key, vk);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("F5")]          // no modifier
    [InlineData("Ctrl")]        // no key
    [InlineData("Ctrl+A+B")]    // two keys
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Foo")]
    [InlineData("Ctrl+Alt+Del")]
    public void Rejects_Invalid(string text)
    {
        Assert.False(HotkeyParser.TryParse(text, out _, out _));
    }
}

public class SettingsLayoutMigrationTests : TempDirTest
{
    [Fact]
    public void OldFileWithOldDefaultHeight_MovesToCompact()
    {
        var path = P("s.json");
        File.WriteAllText(path, "{\"thickness\": 44, \"knownSills\": []}");
        var l = LedgeSettings.Load(path);
        Assert.Equal(30, l.Thickness);
        Assert.Equal(2, l.LayoutVersion);
    }

    [Fact]
    public void OldFileWithCustomHeight_KeepsIt()
    {
        var path = P("s.json");
        File.WriteAllText(path, "{\"thickness\": 56}");
        Assert.Equal(56, LedgeSettings.Load(path).Thickness);
    }

    [Fact]
    public void NewFile_ChoosingOldHeightAgain_IsKept()
    {
        var path = P("s.json");
        new LedgeSettings { Thickness = 44 }.Save(path);
        Assert.Equal(44, LedgeSettings.Load(path).Thickness);
    }

    [Fact]
    public void NewDefaults()
    {
        var s = new LedgeSettings();
        Assert.True(s.KeyboardNavigation);
        Assert.False(s.ProtectFromCapture);
    }
}
