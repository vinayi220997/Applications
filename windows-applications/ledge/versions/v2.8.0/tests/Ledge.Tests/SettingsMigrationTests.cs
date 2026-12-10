using System.Text.Json;
using Ledge.Core;

namespace Ledge.Tests;

public class SettingsMigrationTests : TempDirTest
{
    static readonly string[] OldTools =
    {
        "clipboard", "launcher", "media", "meeting", "perf", "reminder", "pomodoro", "units", "url", "image", "devtools", "text", "color", "browser", "commands", "calendar",
    };
    static readonly string[] NewTools = { "selection", "finder", "files", "meetings" };

    string Write(object o) { var p = P("settings.json"); File.WriteAllText(p, JsonSerializer.Serialize(o)); return p; }

    [Fact] public void OldFormat_NewToolsAdded_RemovedToolStaysAbsent()
    {
        var p = Write(new { enabledSills = OldTools.Where(t => t != "pomodoro").ToArray() });
        var s = LedgeSettings.Load(p);
        foreach (var n in NewTools) Assert.Contains(n, s.EnabledSills);
        Assert.DoesNotContain("pomodoro", s.EnabledSills);
        Assert.Contains("clipboard", s.EnabledSills);
    }

    [Fact] public void OldFormat_KnownSillsBecomeAll()
    {
        var s = LedgeSettings.Load(Write(new { enabledSills = OldTools }));
        Assert.Equal(LedgeSettings.AllSills.OrderBy(x => x), s.KnownSills.OrderBy(x => x));
    }

    [Fact] public void OldFormat_PomodoroDisabled_StaysDisabledAfterSecondLoad()
    {
        var p = Write(new { enabledSills = OldTools.Where(t => t != "pomodoro").ToArray() });
        var s = LedgeSettings.Load(p);
        s.Save(p);
        var again = LedgeSettings.Load(p);
        Assert.DoesNotContain("pomodoro", again.EnabledSills);
        Assert.Contains("finder", again.EnabledSills);
    }

    [Fact] public void OldFormat_NewToolInsertedNearNeighbour()
    {
        var s = LedgeSettings.Load(Write(new { enabledSills = new[] { "clipboard", "launcher" } }));
        Assert.Equal("selection", s.EnabledSills[0]); // nothing before it in default order
        Assert.True(s.EnabledSills.IndexOf("meetings") > s.EnabledSills.IndexOf("launcher"));
    }

    [Fact] public void OldFormat_OldToolsNotInEnabledList_DoNotComeBack()
    {
        var s = LedgeSettings.Load(Write(new { enabledSills = new[] { "clipboard" } }));
        Assert.DoesNotContain("media", s.EnabledSills);
        Assert.Contains("files", s.EnabledSills);
    }

    [Fact] public void NewFormat_RemovedNewToolStaysRemoved()
    {
        var enabled = LedgeSettings.AllSills.Where(t => t != "finder").ToArray();
        var p = Write(new { enabledSills = enabled, knownSills = LedgeSettings.AllSills });
        var s = LedgeSettings.Load(p);
        Assert.DoesNotContain("finder", s.EnabledSills);
        Assert.Equal(enabled.Length, s.EnabledSills.Count);
    }

    [Fact] public void NewFormat_SaveLoadRoundTrip_KeepsUserChoice()
    {
        var s = new LedgeSettings();
        s.EnabledSills.Remove("meetings");
        var p = P("s.json");
        s.Save(p);
        Assert.DoesNotContain("meetings", LedgeSettings.Load(p).EnabledSills);
    }

    [Fact] public void KnownSillsPartial_OnlyUnknownToolAdded()
    {
        var known = LedgeSettings.AllSills.Where(t => t != "files").ToArray();
        var enabled = known.Where(t => t != "text").ToArray();
        var s = LedgeSettings.Load(Write(new { enabledSills = enabled, knownSills = known }));
        Assert.Contains("files", s.EnabledSills);
        Assert.DoesNotContain("text", s.EnabledSills);
        Assert.Contains("files", s.KnownSills);
    }

    [Fact] public void FreshSettings_Normalize_KeepsEnabledUnchanged()
    {
        var s = new LedgeSettings();
        var before = s.EnabledSills.ToList();
        s.Normalize();
        Assert.Equal(before, s.EnabledSills);
    }

    [Fact] public void Normalize_DropsUnknownIdsAndDuplicates()
    {
        var s = new LedgeSettings { EnabledSills = new() { "clipboard", "bogus", "clipboard" } };
        s.Normalize();
        Assert.DoesNotContain("bogus", s.EnabledSills);
        Assert.Single(s.EnabledSills, "clipboard");
    }

    [Fact] public void Normalize_NullKnownSills_TreatedAsEmpty_AddsAllMissing()
    {
        var s = new LedgeSettings { KnownSills = null!, EnabledSills = new() { "clipboard" } };
        s.Normalize();
        Assert.Equal(LedgeSettings.AllSills.Length, s.EnabledSills.Count);
    }

    [Fact] public void Load_MissingFile_Defaults()
    {
        var s = LedgeSettings.Load(P("nothing.json"));
        Assert.Equal(LedgeSettings.AllSills.Length, s.EnabledSills.Count);
    }

    [Fact] public void Load_CorruptFile_DoesNotThrow() 
    {
        File.WriteAllText(P("bad.json"), "{ not json");
        Assert.NotNull(LedgeSettings.Load(P("bad.json")));
    }

    [Fact] public void Load_OtherSettingsPreservedDuringMigration()
    {
        var s = LedgeSettings.Load(Write(new { enabledSills = OldTools, thickness = 60 }));
        Assert.Equal(60, s.Thickness);
    }
}
