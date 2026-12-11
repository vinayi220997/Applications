using Avalonia.Threading;
using Ledge.App.Platform;
using Ledge.App.Ui;
using Ledge.Core;

namespace Ledge.App;

/// <summary>
/// Copy Deck at app level: owns the deck store, collects copies while collection is on, and runs the
/// sequential paste through the platform. The UI (CopyDeckSill) and global shortcuts call into this.
/// </summary>
public static class CopyDeckService
{
    public static DeckStore Store { get; private set; } = null!;
    /// <summary>Raised on the UI thread when decks, collection state or paste progress change.</summary>
    public static event Action? Changed;

    public static bool IsPasting { get; private set; }
    /// <summary>Last paste status line ("Pasting 3 of 8…", "Pasted 8 items.", or the error).</summary>
    public static string? Status { get; private set; }
    public static bool StatusIsError { get; private set; }

    static CancellationTokenSource? _cancel;
    static readonly Dictionary<string, int> _next = new();
    static bool _storageWarned;

    /// <summary>3.0 (P3): Copy Deck is on when its extension is installed and turned on (its only switch).</summary>
    public static bool DeckOn => Extensions.ExtensionManager.IsToolOn("deck");

    public const int HkToggle = 21, HkOpen = 22, HkPasteAll = 23, HkPasteNext = 24, HkNew = 25, HkSwitch = 26;

    public static void Init(string? path = null)
    {
        try { Store = new DeckStore(path); }
        catch (Exception ex)
        {
            Log.Error("deck store load", ex);
            Store = new DeckStore(path ?? AppPaths.File("decks-recovered.json"));
        }
        ApplySettings();
        var s = AppHost.Settings;
        var on = DeckOn && s.DeckStartup switch
        {
            DeckStartup.On => true,
            DeckStartup.RememberLast => Store.SavedCollecting,
            _ => false,
        };
        Store.SetCollecting(on);
        Store.Changed += Raise;
        // turning the Copy Deck extension off or on stops collection and frees or takes back its shortcuts
        var wasOn = DeckOn;
        Extensions.ExtensionManager.Changed += () =>
        {
            if (DeckOn == wasOn) return;
            wasOn = DeckOn;
            ApplySettings();
            if (Avalonia.Application.Current != null) U.Safe(() => RegisterHotkeys());
        };
    }

    // Init runs before Avalonia starts; touching the dispatcher that early breaks its main loop.
    static void Raise() { if (Avalonia.Application.Current != null) Dispatcher.UIThread.Post(() => Changed?.Invoke()); }

    public static void ApplySettings()
    {
        var s = AppHost.Settings;
        Store.AutoSave = s.DeckAutoSave;
        Store.Rules = new DeckRules
        {
            Text = s.DeckCollectText,
            Images = s.DeckCollectImages,
            Links = s.DeckCollectLinks,
            Files = s.DeckCollectFiles,
            MaxItemsPerDeck = s.DeckMaxItems,
            MaxStorageBytes = s.DeckMaxStorageMb * 1024L * 1024,
        };
        if (!DeckOn && Store.Collecting) Store.SetCollecting(false);
        if (s.DeckAutoSave) Store.Flush();
        Raise();
    }

    /// <summary>Called for every new copy (after it is added to the history). Does nothing unless collection is on.</summary>
    public static void OnCopied(ClipItem item, byte[]? png)
    {
        if (!Store.Collecting || !DeckOn) return;
        var deck = Store.Current;
        var r = Store.Collect(item, png);
        switch (r)
        {
            case CollectResult.Added:
                Toast.Show($"Added to {deck.Name} · {deck.Items.Count} item{(deck.Items.Count == 1 ? "" : "s")}", seconds: 2);
                if (!_storageWarned && Store.StorageNearlyFull)
                {
                    _storageWarned = true;
                    Toast.Show($"Copy Deck storage is over 80% of its {AppHost.Settings.DeckMaxStorageMb} MB limit. Clear old decks in Settings › Copy Deck.", error: true, seconds: 8);
                }
                break;
            case CollectResult.DeckFull:
                Toast.Show($"{deck.Name} is full ({AppHost.Settings.DeckMaxItems} items). That copy was not added. Start a new deck or raise the limit in Settings.", error: true, seconds: 6);
                break;
            case CollectResult.ImageTooLarge:
                Toast.Show("That image is too large for Copy Deck (over 25 MB), so it was not added.", error: true, seconds: 5);
                break;
            case CollectResult.StorageFull:
                Toast.Show("Copy Deck storage is full, so that image was not added. Clear old decks in Settings › Copy Deck.", error: true, seconds: 6);
                break;
        }
    }

    // ------------------------------------------------------------------ actions

    public static void ToggleCollecting()
    {
        if (!DeckOn) { Toast.Show("Copy Deck is turned off. Turn it on in Settings › Extensions."); return; }
        Store.SetCollecting(!Store.Collecting);
        Toast.Show(Store.Collecting
            ? $"Copy Deck is collecting into {Store.Current.Name}. Copy as usual; press {Pretty(AppHost.Settings.DeckToggleHotkey)} to stop."
            : $"Copy Deck stopped collecting. {Store.Current.Name} has {Store.Current.Items.Count} items.", seconds: 3);
    }

    public static void NewDeck()
    {
        var d = Store.Create();
        Toast.Show($"Created {d.Name}. New copies go here" + (Store.Collecting ? "." : " when collection is on."));
    }

    public static void SwitchDeck(int direction = 1)
    {
        if (Store.Decks.Count < 2) { Toast.Show($"Only one deck ({Store.Current.Name}). Create another with {Pretty(AppHost.Settings.DeckNewHotkey)}."); return; }
        var d = Store.SelectNext(direction);
        Toast.Show($"Current deck: {d.Name} · {d.Items.Count} items");
    }

    public static void OpenPanel()
    {
        var bar = App.Bar;
        if (bar == null) return;
        if (!bar.IsVisible) bar.Toggle();
        bar.Activate();
        bar.ShowPanel("deck");
    }

    static string Pretty(string hk) => string.IsNullOrWhiteSpace(hk) ? "the shortcut" : HotkeyConflicts.Normalize(hk);

    public static int NextIndex(Deck d) => _next.TryGetValue(d.Id, out var i) && i < d.Items.Count ? i : 0;

    /// <summary>
    /// Pastes the whole current deck into the app that was in front. A second call while pasting cancels.
    /// <paramref name="fromHotkey"/>: the target is the app in front right now (not the one before Ledge's panel).
    /// </summary>
    public static async Task PasteAllAsync(bool fromHotkey)
    {
        if (IsPasting) { _cancel?.Cancel(); return; }
        var deck = Store.Current;
        var items = deck.Items.ToList();
        if (items.Count == 0) { SetStatus($"{deck.Name} is empty. Turn on collection and copy something first.", true); return; }
        var outcome = await RunAsync(items, fromHotkey, showProgress: true);
        if (outcome == null) return;
        if (outcome.Complete)
        {
            _next[deck.Id] = 0;
            SetStatus($"Pasted all {outcome.Total} items from {deck.Name}.", false);
            if (AppHost.Settings.DeckClearAfterPaste) Store.Clear(deck.Id);
        }
        else
        {
            _next[deck.Id] = outcome.StoppedAt ?? 0;
            SetStatus($"{outcome.Error} {outcome.Pasted} of {outcome.Total} were pasted. Nothing was removed from the deck. " +
                      "Use Paste next to continue one item at a time, or Copy all as text.", true);
        }
    }

    /// <summary>Step mode (the fallback for apps where automatic pasting is unreliable): pastes the next item and moves on.</summary>
    public static async Task PasteNextAsync(bool fromHotkey)
    {
        if (IsPasting) return;
        var deck = Store.Current;
        if (deck.Items.Count == 0) { SetStatus($"{deck.Name} is empty.", true); return; }
        var i = NextIndex(deck);
        var outcome = await RunAsync(new[] { deck.Items[i] }, fromHotkey, showProgress: false);
        if (outcome == null) return;
        if (outcome.Complete)
        {
            var next = i + 1;
            _next[deck.Id] = next >= deck.Items.Count ? 0 : next;
            SetStatus(next >= deck.Items.Count ? $"Pasted item {i + 1} of {deck.Items.Count}. That was the last one; the next press starts again at 1."
                                               : $"Pasted item {i + 1} of {deck.Items.Count}. Next is item {next + 1}.", false);
        }
        else SetStatus(outcome.Error ?? "Could not paste.", true);
    }

    public static async Task PasteItemAsync(ClipItem item)
    {
        if (IsPasting) return;
        var outcome = await RunAsync(new[] { item }, fromHotkey: false, showProgress: false);
        if (outcome is { Complete: false }) SetStatus(outcome.Error ?? "Could not paste.", true);
    }

    static async Task<PasteOutcome?> RunAsync(IReadOnlyList<ClipItem> items, bool fromHotkey, bool showProgress)
    {
        App.Bar?.OpenFlyout?.Hide();
        if (fromHotkey) AppHost.Platform.PollForeground();
        if (!await AppHost.Platform.WaitForModifiersReleasedAsync(3000))
        {
            SetStatus("Release the shortcut keys to start pasting. Nothing was pasted.", true);
            return null;
        }
        IsPasting = true;
        _cancel = new CancellationTokenSource();
        Raise();
        try
        {
            var paster = new DeckPaster(new PlatformPasteTarget(Store.ImageDir))
            {
                DelayMs = AppHost.Settings.DeckPasteDelayMs,
                EnterBetweenItems = AppHost.Settings.DeckEnterBetween,
            };
            var progress = new Progress<PasteProgress>(p =>
            {
                Status = p.Message; StatusIsError = false;
                if (showProgress && p.Done < p.Total) Toast.Show(p.Message + (p.Total > 1 ? $" Press {Pretty(AppHost.Settings.DeckPasteAllHotkey)} to stop." : ""), seconds: 2);
                Changed?.Invoke();
            });
            var outcome = await paster.PasteAsync(items, progress, _cancel.Token);
            await RestoreClipboardAsync();
            return outcome;
        }
        catch (Exception ex)
        {
            Log.Error("deck paste", ex);
            SetStatus("Pasting failed: " + ex.Message, true);
            return null;
        }
        finally
        {
            IsPasting = false;
            _cancel = null;
            Raise();
        }
    }

    /// <summary>Puts back the user's latest copy so Copy Deck doesn't leave the clipboard changed.</summary>
    static async Task RestoreClipboardAsync()
    {
        await Task.Delay(400);
        var last = AppHost.Clipboard.Items.OrderByDescending(i => i.Copied).FirstOrDefault();
        if (last == null) return;
        try { await AppHost.Platform.SetClipboardAsync(last, AppHost.Clipboard.ImageDir); } catch (Exception ex) { Log.Error("deck restore clipboard", ex); }
    }

    public static async Task CopyAllAsTextAsync()
    {
        var deck = Store.Current;
        var (text, skipped) = DeckPaster.CombineAsText(deck.Items);
        if (text.Length == 0) { SetStatus(skipped > 0 ? "This deck only has images, which can't be combined into text. Use Paste Entire Deck or Paste next." : $"{deck.Name} is empty.", true); return; }
        await AppHost.Platform.SetClipboardTextAsync(text);
        var n = deck.Items.Count - skipped;
        SetStatus($"Copied {n} item{(n == 1 ? "" : "s")} as one text, one per line. Press Ctrl+V anywhere." + (skipped > 0 ? $" {skipped} image{(skipped == 1 ? " was" : "s were")} left out." : ""), skipped > 0);
    }

    static void SetStatus(string message, bool error)
    {
        Status = message;
        StatusIsError = error;
        Toast.Show(message, error, error ? 7 : 3);
        Raise();
    }

    public static void ClearStatus() { Status = null; StatusIsError = false; }

    public static void Flush()
    {
        try { Store?.Flush(); } catch (Exception ex) { Log.Error("deck flush", ex); }
    }

    // ------------------------------------------------------------------ shortcuts

    public static IEnumerable<(int Id, string Name, string Hotkey, Action Action)> Shortcuts()
    {
        var s = AppHost.Settings;
        yield return (HkToggle, "Start/stop collecting", s.DeckToggleHotkey, ToggleCollecting);
        yield return (HkOpen, "Open Copy Deck", s.DeckOpenHotkey, OpenPanel);
        yield return (HkPasteAll, "Paste entire deck", s.DeckPasteAllHotkey, () => _ = PasteAllAsync(true));
        yield return (HkPasteNext, "Paste next item", s.DeckPasteNextHotkey, () => _ = PasteNextAsync(true));
        yield return (HkNew, "New deck", s.DeckNewHotkey, NewDeck);
        yield return (HkSwitch, "Switch deck", s.DeckSwitchHotkey, () => SwitchDeck());
    }

    /// <summary>Registers Copy Deck shortcuts; returns the ones that failed or clash, as readable messages.</summary>
    public static List<string> RegisterHotkeys()
    {
        var problems = new List<string>();
        var s = AppHost.Settings;
        var all = Shortcuts().ToList();
        var dups = HotkeyConflicts.Duplicates(new[] { ("Show/hide bar", s.ToggleHotkey), ("Clipboard history", s.ClipboardHotkey) }
            .Concat(all.Select(a => (a.Name, a.Hotkey))));
        var skip = new HashSet<string>(dups.Select(d => d.B));
        foreach (var d in dups) problems.Add($"{d.Hotkey} is set for both “{d.A}” and “{d.B}”");
        foreach (var (id, name, hk, action) in all)
        {
            if (!DeckOn || string.IsNullOrWhiteSpace(hk) || skip.Contains(name)) { AppHost.Platform.UnregisterHotkey(id); continue; }
            void Run() => Dispatcher.UIThread.Post(() => U.Safe(action));
            if (!AppHost.Platform.RegisterHotkey(id, hk, Run) && OperatingSystem.IsWindows())
                problems.Add($"{HotkeyConflicts.Normalize(hk)} (“{name}”) is already taken by another app");
        }
        return problems;
    }

    public static void UnregisterHotkeys()
    {
        foreach (var (id, _, _, _) in Shortcuts()) AppHost.Platform.UnregisterHotkey(id);
    }

    /// <summary>Connects the platform's paste primitives to the sequencing logic in Core.</summary>
    sealed class PlatformPasteTarget(string imageDir) : IPasteTarget
    {
        static readonly KeyChord CtrlV = new(new[] { KeyChord.VkControl }, (ushort)'V');
        static readonly KeyChord Enter = new(Array.Empty<ushort>(), 0x0D);
        public Task SetClipboardAsync(ClipItem item) => AppHost.Platform.SetClipboardAsync(item, imageDir);
        public bool FocusTarget() => AppHost.Platform.FocusPasteTarget();
        public bool TargetInFront() => AppHost.Platform.PasteTargetInFront();
        public void PressPaste() => AppHost.Platform.SendChordNow(CtrlV);
        public void PressEnter() => AppHost.Platform.SendChordNow(Enter);
        public Task DelayAsync(int ms) => Task.Delay(ms);
    }
}
