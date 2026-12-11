using Ledge.Core;
using Xunit;

namespace Ledge.Tests;

/// <summary>2.6.0_UI1: accent colour setting and "Find a setting".</summary>
public class Win11UiTests
{
    [Theory]
    [InlineData("#0078d4", "#0078D4")]
    [InlineData("0078D4", "#0078D4")]
    [InlineData("  #e3008c ", "#E3008C")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("#12345", "")]
    [InlineData("#GGGGGG", "")]
    [InlineData("#0078D4FF", "")]
    [InlineData("blue", "")]
    public void NormalizeAccent(string? input, string expected) => Assert.Equal(expected, LedgeSettings.NormalizeAccent(input));

    [Fact]
    public void AccentDefaultsToWindowsAndSurvivesNormalize()
    {
        var s = new LedgeSettings();
        Assert.Equal("", s.AccentColor);
        s.AccentColor = "8764b8";
        s.Normalize();
        Assert.Equal("#8764B8", s.AccentColor);
        s.AccentColor = "not a colour";
        s.Normalize();
        Assert.Equal("", s.AccentColor);
    }

    static readonly List<SettingsSearchEntry> Index = new()
    {
        new("general", "General", "General"),
        new("general", "General", "App theme", "Light, dark, or follow Windows"),
        new("general", "General", "Notifications", "Ledge's short messages", "General"),
        new("personalization", "Personalization", "Personalization"),
        new("personalization", "Personalization", "App theme", "Select which app theme to display"),
        new("personalization", "Personalization", "Accent colour", "Used for switches, buttons and highlights. Follows Windows unless you pick one"),
        new("personalization", "Personalization", "Backdrop style", "Select the background style for the bar"),
        new("awake", "Keep Awake", "Keep Awake"),
        new("awake", "Keep Awake", "Keep the screen on", "Stop the display from turning off"),
        new("clipboard", "Clipboard history", "Clipboard history"),
        new("clipboard", "Clipboard history", "Items to keep", "Older unpinned items are removed", "History"),
    };

    [Fact]
    public void TitlePrefixRanksFirst()
    {
        var r = SettingsSearch.Find(Index, "accent");
        Assert.Equal("Accent colour", r[0].Title);
        Assert.Equal("personalization", r[0].PageId);
    }

    [Fact]
    public void AllWordsMustMatchAnywhere()
    {
        var r = SettingsSearch.Find(Index, "keep screen");
        Assert.Single(r);
        Assert.Equal("Keep the screen on", r[0].Title);
        Assert.Empty(SettingsSearch.Find(Index, "keep zebra"));
    }

    [Fact]
    public void PageItselfBeatsItsCardsOnTie()
    {
        var r = SettingsSearch.Find(Index, "keep awake");
        Assert.Equal("awake", r[0].PageId);
        Assert.Equal("Keep Awake", r[0].Title);
    }

    [Fact]
    public void SameTitleOnTwoPagesKeepsBoth()
    {
        var r = SettingsSearch.Find(Index, "app theme");
        Assert.Equal(2, r.Count);
        Assert.Contains(r, e => e.PageId == "general");
        Assert.Contains(r, e => e.PageId == "personalization");
    }

    [Fact]
    public void DuplicatesOnOnePageAreDropped()
    {
        var list = Index.Concat(new[] { new SettingsSearchEntry("personalization", "Personalization", "Accent colour") }).ToList();
        Assert.Single(SettingsSearch.Find(list, "accent colour"));
    }

    [Fact]
    public void MatchesDescriptionPageAndSection()
    {
        Assert.Contains(SettingsSearch.Find(Index, "background"), e => e.Title == "Backdrop style");
        Assert.Contains(SettingsSearch.Find(Index, "history"), e => e.Title == "Items to keep");
    }

    [Fact]
    public void EmptyQueryAndMaxAreRespected()
    {
        Assert.Empty(SettingsSearch.Find(Index, "   "));
        Assert.Empty(SettingsSearch.Find(Index, null));
        Assert.Equal(2, SettingsSearch.Find(Index, "e", max: 2).Count);
        Assert.Empty(SettingsSearch.Find(Index, "e", max: 0));
    }

    [Fact]
    public void CaseInsensitive()
    {
        Assert.Equal("Accent colour", SettingsSearch.Find(Index, "ACCENT")[0].Title);
    }
}
