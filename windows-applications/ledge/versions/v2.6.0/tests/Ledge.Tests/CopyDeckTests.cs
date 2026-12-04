using Ledge.Core;

namespace Ledge.Tests;

public class DeckStoreTests : TempDirTest
{
    DeckStore New(FakeClock? clock = null) => new(P("decks.json"), clock ?? new FakeClock());
    static ClipItem T(string s) => new() { Kind = ClipKind.Text, Text = s };
    static ClipItem U(string s) => new() { Kind = ClipKind.Url, Text = s };
    static ClipItem F(params string[] f) => new() { Kind = ClipKind.Files, Files = f.ToList() };
    static ClipItem Img() => new() { Kind = ClipKind.Image, ImageWidth = 2, ImageHeight = 2 };
    static byte[] Png(byte seed = 1) => new byte[] { 0x89, 0x50, 0x4E, 0x47, seed, 2, 3 };

    [Fact]
    public void StartsWithOneEmptyDeckNotCollecting()
    {
        var s = New();
        Assert.Single(s.Decks);
        Assert.Equal("Deck 1", s.Current.Name);
        Assert.False(s.Collecting);
        Assert.Empty(s.Current.Items);
    }

    [Fact]
    public void CollectsOnlyWhileOn()
    {
        var s = New();
        Assert.Equal(CollectResult.NotCollecting, s.Collect(T("a")));
        Assert.Empty(s.Current.Items);
        s.SetCollecting(true);
        Assert.Equal(CollectResult.Added, s.Collect(T("a")));
        s.SetCollecting(false);
        Assert.Equal(CollectResult.NotCollecting, s.Collect(T("b")));
        Assert.Single(s.Current.Items);
    }

    [Fact]
    public void KeepsDuplicatesInOrder()
    {
        var s = New(); s.SetCollecting(true);
        s.Collect(T("x")); s.Collect(T("y")); s.Collect(T("x"));
        Assert.Equal(new[] { "x", "y", "x" }, s.Current.Items.Select(i => i.Text));
        Assert.Equal(3, s.Current.Items.Select(i => i.Id).Distinct().Count());
    }

    [Fact]
    public void CollectedItemIsACopyNotTheHistoryItem()
    {
        var s = New(); s.SetCollecting(true);
        var src = T("a");
        s.Collect(src);
        Assert.NotEqual(src.Id, s.Current.Items[0].Id);
        src.Text = "changed";
        Assert.Equal("a", s.Current.Items[0].Text);
    }

    [Theory]
    [InlineData(ClipKind.Text, "Text")]
    [InlineData(ClipKind.Html, "Text")]
    [InlineData(ClipKind.Url, "Links")]
    [InlineData(ClipKind.Files, "Files")]
    [InlineData(ClipKind.Image, "Images")]
    public void RespectsTypeToggles(ClipKind kind, string rule)
    {
        var s = New(); s.SetCollecting(true);
        typeof(DeckRules).GetProperty(rule)!.SetValue(s.Rules, false);
        var item = kind switch
        {
            ClipKind.Files => F("C:\\a.txt"),
            ClipKind.Image => Img(),
            _ => new ClipItem { Kind = kind, Text = "t", RichData = "<b>t</b>" },
        };
        Assert.Equal(CollectResult.KindDisabled, s.Collect(item, kind == ClipKind.Image ? Png() : null));
        Assert.Empty(s.Current.Items);
    }

    [Fact]
    public void RejectsEmptyItems()
    {
        var s = New(); s.SetCollecting(true);
        Assert.Equal(CollectResult.Empty, s.Collect(T("")));
        Assert.Equal(CollectResult.Empty, s.Collect(Img(), null));
        Assert.Equal(CollectResult.Empty, s.Collect(F()));
    }

    [Fact]
    public void StopsAtMaxItems()
    {
        var s = New(); s.SetCollecting(true);
        s.Rules.MaxItemsPerDeck = 2;
        s.Collect(T("1")); s.Collect(T("2"));
        Assert.Equal(CollectResult.DeckFull, s.Collect(T("3")));
        Assert.Equal(2, s.Current.Items.Count);
    }

    [Fact]
    public void StoresImagesSeparatelyAndRejectsLargeOnes()
    {
        var s = New(); s.SetCollecting(true);
        Assert.Equal(CollectResult.Added, s.Collect(Img(), Png()));
        var file = s.Current.Items[0].ImageFile!;
        Assert.True(File.Exists(Path.Combine(s.ImageDir, file)));
        Assert.DoesNotContain("0x89", File.ReadAllText(P("decks.json")));
        s.Rules.MaxImageBytes = 3;
        Assert.Equal(CollectResult.ImageTooLarge, s.Collect(Img(), Png(2)));
    }

    [Fact]
    public void StorageLimitBlocksImages()
    {
        var s = New(); s.SetCollecting(true);
        s.Rules.MaxStorageBytes = s.StorageBytes() + 3;
        Assert.Equal(CollectResult.StorageFull, s.Collect(Img(), Png()));
        Assert.True(s.StorageNearlyFull);
    }

    [Fact]
    public void SameImageTwiceSharesOneFileUntilBothRemoved()
    {
        var s = New(); s.SetCollecting(true);
        s.Collect(Img(), Png()); s.Collect(Img(), Png());
        var items = s.Current.Items.ToList();
        Assert.Equal(items[0].ImageFile, items[1].ImageFile);
        var path = Path.Combine(s.ImageDir, items[0].ImageFile!);
        s.RemoveItem(s.Current.Id, items[0].Id);
        Assert.True(File.Exists(path));
        s.RemoveItem(s.Current.Id, items[1].Id);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void PersistsDecksOrderAndSettingsAcrossRestart()
    {
        var s = New(); s.SetCollecting(true);
        s.Collect(T("a")); s.Collect(U("https://x.org")); s.Collect(F("C:\\f.txt"));
        s.Move(s.Current.Id, s.Current.Items[2].Id, 0);
        var second = s.Create("Work");
        s.SetDefault(second.Id);
        s.Select(s.Decks[0].Id);

        var r = New();
        Assert.Equal(2, r.Decks.Count);
        Assert.Equal("Work", r.Current.Name); // default deck is selected at start
        Assert.Equal(second.Id, r.DefaultId);
        Assert.True(r.SavedCollecting);
        Assert.Equal(new[] { ClipKind.Files, ClipKind.Text, ClipKind.Url }, r.Decks[0].Items.Select(i => i.Kind));
    }

    [Fact]
    public void WithoutAutoSaveNothingIsWrittenUntilFlush()
    {
        var s = New(); s.AutoSave = false; s.SetCollecting(true);
        s.Collect(T("a"));
        Assert.True(s.HasUnsavedChanges);
        Assert.Empty(New().Current.Items);
        s.Flush();
        Assert.Single(New().Current.Items);
    }

    [Fact]
    public void CreateRenameDeleteSwitch()
    {
        var s = New();
        var b = s.Create();
        Assert.Equal("Deck 2", b.Name);
        Assert.Equal(b.Id, s.Current.Id);
        s.Rename(b.Id, "  Research  ");
        Assert.Equal("Research", b.Name);
        Assert.Throws<ArgumentException>(() => s.Rename(b.Id, " "));
        Assert.Equal(s.Decks[0].Id, s.SelectNext().Id);
        Assert.Equal(b.Id, s.SelectNext(-1).Id);
        s.SetDefault(b.Id);
        s.Delete(b.Id);
        Assert.Single(s.Decks);
        Assert.Null(s.DefaultId);
        Assert.Equal(s.Decks[0].Id, s.Current.Id);
    }

    [Fact]
    public void DeletingLastDeckEmptiesIt()
    {
        var s = New(); s.SetCollecting(true); s.Collect(T("a"));
        s.Delete(s.Current.Id);
        Assert.Single(s.Decks);
        Assert.Empty(s.Current.Items);
    }

    [Fact]
    public void NewDeckNameSkipsTakenNames()
    {
        var s = New();
        s.Create("Deck 2");
        Assert.Equal("Deck 3", s.NextName());
    }

    [Fact]
    public void MoveAndMoveByClamp()
    {
        var s = New(); s.SetCollecting(true);
        foreach (var t in new[] { "a", "b", "c" }) s.Collect(T(t));
        var d = s.Current;
        s.Move(d.Id, d.Items[0].Id, 99);
        Assert.Equal("bca", string.Concat(d.Items.Select(i => i.Text)));
        s.MoveBy(d.Id, d.Items[0].Id, -5);
        Assert.Equal("bca", string.Concat(d.Items.Select(i => i.Text)));
        s.MoveBy(d.Id, d.Items[2].Id, -1);
        Assert.Equal("bac", string.Concat(d.Items.Select(i => i.Text)));
    }

    [Fact]
    public void ClearRemovesItemsAndImages()
    {
        var s = New(); s.SetCollecting(true);
        s.Collect(T("a")); s.Collect(Img(), Png());
        var img = Path.Combine(s.ImageDir, s.Current.Items[1].ImageFile!);
        s.Clear(s.Current.Id);
        Assert.Empty(s.Current.Items);
        Assert.False(File.Exists(img));
    }

    [Fact]
    public void CleanOrphansAndDeleteAll()
    {
        var s = New(); s.SetCollecting(true);
        s.Collect(Img(), Png());
        File.WriteAllBytes(Path.Combine(s.ImageDir, "stray.png"), new byte[] { 1 });
        Assert.Equal(1, s.CleanOrphans());
        s.Create("Two");
        s.DeleteAll();
        Assert.Single(s.Decks);
        Assert.Empty(Directory.GetFiles(s.ImageDir));
    }

    [Fact]
    public void CorruptFileStartsFresh()
    {
        File.WriteAllText(P("decks.json"), "{ not json");
        var s = New();
        Assert.Single(s.Decks);
    }

    [Fact]
    public void ChangedFiresOnEdits()
    {
        var s = New(); var n = 0; s.Changed += () => n++;
        s.SetCollecting(true); s.Collect(T("a")); s.Create();
        Assert.Equal(3, n);
    }

    [Fact]
    public void MissingDeckGivesClearError()
    {
        var s = New();
        Assert.Throws<KeyNotFoundException>(() => s.Select("nope"));
    }
}

public class DeckPasterTests
{
    sealed class FakeTarget : IPasteTarget
    {
        public List<string> Log { get; } = new();
        public bool CanFocus = true;
        public int LoseFocusBefore = -1;
        public int BusyFor;
        public int FailItem = -1;
        int _pastes;
        public Task SetClipboardAsync(ClipItem item)
        {
            if (BusyFor-- > 0) throw new IOException("Clipboard is in use by another app.");
            if (item.Text == "bad" || _pastes == FailItem) throw new InvalidOperationException("Could not put item on the clipboard.");
            Log.Add("set:" + (item.Text ?? item.Kind.ToString()));
            return Task.CompletedTask;
        }
        public bool FocusTarget() { Log.Add("focus"); return CanFocus; }
        public bool TargetInFront() => _pastes != LoseFocusBefore;
        public void PressPaste() { _pastes++; Log.Add("paste"); }
        public void PressEnter() => Log.Add("enter");
        public Task DelayAsync(int ms) => Task.CompletedTask;
    }

    static List<ClipItem> Items(params string[] t) => t.Select(x => new ClipItem { Kind = ClipKind.Text, Text = x }).ToList();

    [Fact]
    public async Task PastesEveryItemInOrderWithEnterBetween()
    {
        var t = new FakeTarget();
        var progress = new List<PasteProgress>();
        var r = await new DeckPaster(t).PasteAsync(Items("a", "b", "c"), new SyncProgress<PasteProgress>(progress.Add));
        Assert.True(r.Complete);
        Assert.Equal(new[] { "focus", "set:a", "paste", "enter", "set:b", "paste", "enter", "set:c", "paste" }, t.Log);
        Assert.Equal(3, progress.Last().Done);
    }

    [Fact]
    public async Task NoEnterWhenDisabledOrAroundImages()
    {
        var t = new FakeTarget();
        var items = Items("a");
        items.Add(new ClipItem { Kind = ClipKind.Image });
        await new DeckPaster(t).PasteAsync(items);
        Assert.DoesNotContain("enter", t.Log);
        var t2 = new FakeTarget();
        await new DeckPaster(t2) { EnterBetweenItems = false }.PasteAsync(Items("a", "b"));
        Assert.DoesNotContain("enter", t2.Log);
    }

    [Fact]
    public async Task EmptyDeckAndNoTarget()
    {
        Assert.False((await new DeckPaster(new FakeTarget()).PasteAsync(Items())).Complete);
        var r = await new DeckPaster(new FakeTarget { CanFocus = false }).PasteAsync(Items("a"));
        Assert.Equal(0, r.Pasted);
        Assert.Equal(0, r.StoppedAt);
        Assert.Contains("no app", r.Error);
    }

    [Fact]
    public async Task RetriesBusyClipboard()
    {
        var t = new FakeTarget { BusyFor = 3 };
        var r = await new DeckPaster(t).PasteAsync(Items("a", "b"));
        Assert.True(r.Complete);
    }

    [Fact]
    public async Task StopsAndReportsItemWhenClipboardKeepsFailing()
    {
        var t = new FakeTarget();
        var r = await new DeckPaster(t).PasteAsync(Items("a", "bad", "c"));
        Assert.Equal(1, r.Pasted);
        Assert.Equal(1, r.StoppedAt);
        Assert.Contains("item 2 of 3", r.Error);
        Assert.DoesNotContain("set:c", t.Log); // never skips ahead
    }

    [Fact]
    public async Task StopsWhenTargetLosesFocus()
    {
        var t = new FakeTarget { LoseFocusBefore = 2 };
        var r = await new DeckPaster(t).PasteAsync(Items("a", "b", "c"));
        Assert.Equal(2, r.Pasted);
        Assert.Equal(2, r.StoppedAt);
        Assert.Contains("no longer in front", r.Error);
    }

    [Fact]
    public async Task Cancels()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var r = await new DeckPaster(new FakeTarget()).PasteAsync(Items("a"), null, cts.Token);
        Assert.Equal(0, r.Pasted);
        Assert.False(r.Complete);
    }

    [Fact]
    public void CombineAsTextJoinsAndCountsImages()
    {
        var items = Items("a", "b");
        items.Add(new ClipItem { Kind = ClipKind.Image });
        items.Add(new ClipItem { Kind = ClipKind.Files, Files = new() { "C:\\x", "C:\\y" } });
        var (text, skipped) = DeckPaster.CombineAsText(items, "\n");
        Assert.Equal("a\nb\nC:\\x\nC:\\y", text);
        Assert.Equal(1, skipped);
    }

    sealed class SyncProgress<T>(Action<T> a) : IProgress<T> { public void Report(T v) => a(v); }
}

public class HotkeyConflictTests
{
    [Theory]
    [InlineData("ctrl+shift+c", "Ctrl+Shift+C")]
    [InlineData("Shift + Alt + Ctrl + v", "Ctrl+Alt+Shift+V")]
    [InlineData("win+ctrl+right", "Ctrl+Win+Right")]
    [InlineData("Ctrl+Alt+F5", "Ctrl+Alt+F5")]
    public void Normalizes(string input, string expected) => Assert.Equal(expected, HotkeyConflicts.Normalize(input));

    [Theory]
    [InlineData("Ctrl+Shift+C")]
    [InlineData("shift+ctrl+v")]
    [InlineData("Ctrl+Shift+D")]
    [InlineData("Win+V")]
    public void FlagsCommonShortcuts(string hk) => Assert.NotNull(HotkeyConflicts.CommonUse(hk));

    [Fact]
    public void DefaultDeckShortcutsAreFreeAndDistinct()
    {
        var s = new LedgeSettings();
        var all = new[]
        {
            ("Show bar", s.ToggleHotkey), ("Clipboard", s.ClipboardHotkey),
            ("Toggle", s.DeckToggleHotkey), ("Open", s.DeckOpenHotkey), ("Paste all", s.DeckPasteAllHotkey),
            ("Paste next", s.DeckPasteNextHotkey), ("New", s.DeckNewHotkey), ("Switch", s.DeckSwitchHotkey),
        };
        Assert.Empty(HotkeyConflicts.Duplicates(all));
        foreach (var (_, hk) in all)
        {
            Assert.True(HotkeyParser.TryParse(hk, out _, out _), hk);
            Assert.Null(HotkeyConflicts.CommonUse(hk));
        }
    }

    [Fact]
    public void FindsDuplicates()
    {
        var d = HotkeyConflicts.Duplicates(new[] { ("A", "Ctrl+Alt+X"), ("B", "alt+ctrl+x"), ("C", ""), ("D", "") });
        Assert.Single(d);
        Assert.Equal(("A", "B", "Ctrl+Alt+X"), d[0]);
    }

    [Theory]
    [InlineData("Ctrl+Left", 0x25u)]
    [InlineData("Ctrl+Up", 0x26u)]
    [InlineData("Ctrl+Right", 0x27u)]
    [InlineData("Ctrl+Down", 0x28u)]
    public void ParsesArrowKeys(string hk, uint vk)
    {
        Assert.True(HotkeyParser.TryParse(hk, out _, out var v));
        Assert.Equal(vk, v);
    }

    [Fact]
    public void DeckSettingsClamp()
    {
        var s = new LedgeSettings { DeckMaxItems = 0, DeckMaxStorageMb = 1, DeckPasteDelayMs = 1, DeckToggleHotkey = null! };
        s.Normalize();
        Assert.Equal(5, s.DeckMaxItems);
        Assert.Equal(50, s.DeckMaxStorageMb);
        Assert.Equal(100, s.DeckPasteDelayMs);
        Assert.Equal("", s.DeckToggleHotkey);
    }
}
