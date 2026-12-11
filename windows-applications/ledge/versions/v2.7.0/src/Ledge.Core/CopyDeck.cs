using System.Security.Cryptography;

namespace Ledge.Core;

/// <summary>A named, ordered collection of clipboard items. Items reuse <see cref="ClipItem"/> so they paste exactly like history items.</summary>
public sealed class Deck
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Deck";
    public DateTime Created { get; set; } = DateTime.Now;
    public List<ClipItem> Items { get; set; } = new();
}

/// <summary>What the deck file holds: deck metadata and item order. Image bytes live in separate files next to it.</summary>
public sealed class DeckFile
{
    public List<Deck> Decks { get; set; } = new();
    public string? CurrentId { get; set; }
    public string? DefaultId { get; set; }
    public bool Collecting { get; set; }
}

public enum CollectResult { Added, NotCollecting, KindDisabled, DeckFull, ImageTooLarge, StorageFull, Empty }

/// <summary>Which kinds the user lets Copy Deck collect, and the limits.</summary>
public sealed class DeckRules
{
    public bool Text { get; set; } = true;
    public bool Images { get; set; } = true;
    public bool Links { get; set; } = true;
    public bool Files { get; set; } = true;
    public int MaxItemsPerDeck { get; set; } = 100;
    public long MaxImageBytes { get; set; } = 25L * 1024 * 1024;
    public long MaxStorageBytes { get; set; } = 500L * 1024 * 1024;

    public bool Allows(ClipKind kind) => kind switch
    {
        ClipKind.Image => Images,
        ClipKind.Url => Links,
        ClipKind.Files => Files,
        _ => Text, // text, formatted text (HTML/RTF) and colours
    };
}

/// <summary>
/// Copy Deck storage: several decks, one current deck that receives collected items, an optional default deck,
/// and the collection switch. Metadata is a JSON file; images are PNG files in a folder beside it, shared by content hash.
/// </summary>
public sealed class DeckStore
{
    readonly string _path;
    readonly string _imageDir;
    readonly IClock _clock;
    DeckFile _data;
    bool _dirty;

    /// <summary>When false, changes stay in memory until <see cref="Flush"/> (called on exit).</summary>
    public bool AutoSave { get; set; } = true;
    public DeckRules Rules { get; set; } = new();
    public event Action? Changed;

    public DeckStore(string? path = null, IClock? clock = null)
    {
        _path = path ?? AppPaths.File("decks.json");
        _imageDir = Path.Combine(Path.GetDirectoryName(_path)!, "decks");
        _clock = clock ?? SystemClock.Instance;
        Directory.CreateDirectory(_imageDir);
        _data = JsonStore.Load<DeckFile>(_path);
        _data.Decks ??= new();
        foreach (var d in _data.Decks) { d.Items ??= new(); d.Name = string.IsNullOrWhiteSpace(d.Name) ? "Deck" : d.Name; }
        if (_data.Decks.Count == 0) _data.Decks.Add(new Deck { Name = "Deck 1", Created = _clock.Now });
        if (Find(_data.DefaultId) != null) _data.CurrentId = _data.DefaultId;
        if (Find(_data.CurrentId) == null) _data.CurrentId = _data.Decks[0].Id;
        SavedCollecting = _data.Collecting;
    }

    public string ImageDir => _imageDir;
    public IReadOnlyList<Deck> Decks => _data.Decks;
    public Deck Current => Find(_data.CurrentId) ?? _data.Decks[0];
    public string? DefaultId => _data.DefaultId;
    public bool Collecting => _data.Collecting;
    /// <summary>Collection state saved at last exit (for "remember last state" on startup).</summary>
    public bool SavedCollecting { get; }

    Deck? Find(string? id) => id == null ? null : _data.Decks.FirstOrDefault(d => d.Id == id);
    Deck Get(string id) => Find(id) ?? throw new KeyNotFoundException("That deck no longer exists.");

    // ------------------------------------------------------------------ decks

    public string NextName()
    {
        for (var n = _data.Decks.Count + 1; ; n++)
            if (_data.Decks.All(d => !d.Name.Equals($"Deck {n}", StringComparison.OrdinalIgnoreCase))) return $"Deck {n}";
    }

    public Deck Create(string? name = null, bool select = true)
    {
        var deck = new Deck { Name = CleanName(name) ?? NextName(), Created = _clock.Now };
        _data.Decks.Add(deck);
        if (select) _data.CurrentId = deck.Id;
        Commit();
        return deck;
    }

    static string? CleanName(string? name)
    {
        var n = name?.Trim();
        if (string.IsNullOrEmpty(n)) return null;
        return n.Length > 60 ? n[..60] : n;
    }

    public void Rename(string id, string name)
    {
        Get(id).Name = CleanName(name) ?? throw new ArgumentException("A deck needs a name.");
        Commit();
    }

    /// <summary>Deletes a deck and its images. The last deck can't be deleted: it is emptied instead.</summary>
    public void Delete(string id)
    {
        var deck = Get(id);
        if (_data.Decks.Count == 1) { Clear(id); return; }
        var images = deck.Items.Select(i => i.ImageFile).ToList();
        _data.Decks.Remove(deck);
        foreach (var img in images) ReleaseImage(img);
        if (_data.DefaultId == id) _data.DefaultId = null;
        if (_data.CurrentId == id) _data.CurrentId = Find(_data.DefaultId)?.Id ?? _data.Decks[0].Id;
        Commit();
    }

    public void Select(string id)
    {
        _data.CurrentId = Get(id).Id;
        Commit();
    }

    /// <summary>Moves to the next (or previous) deck, wrapping around. Returns the new current deck.</summary>
    public Deck SelectNext(int direction = 1)
    {
        var i = _data.Decks.IndexOf(Current);
        var n = _data.Decks.Count;
        _data.CurrentId = _data.Decks[((i + direction) % n + n) % n].Id;
        Commit();
        return Current;
    }

    public void SetDefault(string? id)
    {
        _data.DefaultId = id == null ? null : Get(id).Id;
        Commit();
    }

    public void SetCollecting(bool on)
    {
        if (_data.Collecting == on) return;
        _data.Collecting = on;
        Commit();
    }

    // ------------------------------------------------------------------ items

    /// <summary>Adds a copy of a clipboard item to the current deck if collection is on and the rules allow it. Duplicates are kept.</summary>
    public CollectResult Collect(ClipItem source, byte[]? png = null)
    {
        if (!_data.Collecting) return CollectResult.NotCollecting;
        return AddTo(Current.Id, source, png);
    }

    /// <summary>Adds a copy of an item to a deck regardless of the collection switch (used by "add to deck" actions).</summary>
    public CollectResult AddTo(string deckId, ClipItem source, byte[]? png = null)
    {
        var deck = Get(deckId);
        if (!Rules.Allows(source.Kind)) return CollectResult.KindDisabled;
        if (source.Kind == ClipKind.Image ? png == null || png.Length == 0
            : source.Kind == ClipKind.Files ? source.Files is not { Count: > 0 }
            : string.IsNullOrEmpty(source.Text)) return CollectResult.Empty;
        if (deck.Items.Count >= Rules.MaxItemsPerDeck) return CollectResult.DeckFull;
        if (png != null && png.Length > Rules.MaxImageBytes) return CollectResult.ImageTooLarge;
        if (png != null && StorageBytes() + png.Length > Rules.MaxStorageBytes) return CollectResult.StorageFull;

        var item = new ClipItem
        {
            Kind = source.Kind,
            Text = source.Text,
            RichData = source.RichData,
            Files = source.Files?.ToList(),
            ImageWidth = source.ImageWidth,
            ImageHeight = source.ImageHeight,
            Sensitive = source.Sensitive,
            Copied = _clock.Now,
        };
        if (png != null) item.ImageFile = SaveImage(png);
        deck.Items.Add(item);
        Commit();
        return CollectResult.Added;
    }

    string SaveImage(byte[] png)
    {
        var name = Convert.ToHexString(SHA256.HashData(png))[..20] + ".png";
        var full = Path.Combine(_imageDir, name);
        if (!File.Exists(full)) File.WriteAllBytes(full, png);
        return name;
    }

    void ReleaseImage(string? name)
    {
        if (name == null || _data.Decks.Any(d => d.Items.Any(i => i.ImageFile == name))) return;
        try { File.Delete(Path.Combine(_imageDir, name)); } catch { }
    }

    public void RemoveItem(string deckId, string itemId)
    {
        var deck = Get(deckId);
        var item = deck.Items.FirstOrDefault(i => i.Id == itemId);
        if (item == null) return;
        deck.Items.Remove(item);
        ReleaseImage(item.ImageFile);
        Commit();
    }

    public void Clear(string deckId)
    {
        var deck = Get(deckId);
        var images = deck.Items.Select(i => i.ImageFile).ToList();
        deck.Items.Clear();
        foreach (var img in images) ReleaseImage(img);
        Commit();
    }

    /// <summary>Moves an item to a new position (0-based); sequence numbers follow the list order.</summary>
    public void Move(string deckId, string itemId, int newIndex)
    {
        var deck = Get(deckId);
        var i = deck.Items.FindIndex(x => x.Id == itemId);
        if (i < 0) return;
        newIndex = Math.Clamp(newIndex, 0, deck.Items.Count - 1);
        if (i == newIndex) return;
        var item = deck.Items[i];
        deck.Items.RemoveAt(i);
        deck.Items.Insert(newIndex, item);
        Commit();
    }

    public void MoveBy(string deckId, string itemId, int delta)
    {
        var i = Get(deckId).Items.FindIndex(x => x.Id == itemId);
        if (i >= 0) Move(deckId, itemId, i + delta);
    }

    // ------------------------------------------------------------------ storage

    public long StorageBytes()
    {
        long total = 0;
        try { total += new FileInfo(_path).Exists ? new FileInfo(_path).Length : 0; } catch { }
        foreach (var name in _data.Decks.SelectMany(d => d.Items).Select(i => i.ImageFile).Where(n => n != null).Distinct())
            try { total += new FileInfo(Path.Combine(_imageDir, name!)).Length; } catch { }
        return total;
    }

    /// <summary>True when storage is above 80% of the limit.</summary>
    public bool StorageNearlyFull => StorageBytes() > Rules.MaxStorageBytes * 0.8;

    /// <summary>Deletes image files no deck refers to (left behind by a crash or an older version).</summary>
    public int CleanOrphans()
    {
        var used = _data.Decks.SelectMany(d => d.Items).Select(i => i.ImageFile).Where(n => n != null).ToHashSet();
        var removed = 0;
        foreach (var f in Directory.EnumerateFiles(_imageDir, "*.png"))
            if (!used.Contains(Path.GetFileName(f))) { try { File.Delete(f); removed++; } catch { } }
        return removed;
    }

    public void DeleteAll()
    {
        _data.Decks.Clear();
        _data.Decks.Add(new Deck { Name = "Deck 1", Created = _clock.Now });
        _data.CurrentId = _data.Decks[0].Id;
        _data.DefaultId = null;
        Commit();
        CleanOrphans();
    }

    public bool HasUnsavedChanges => _dirty;

    void Commit()
    {
        _dirty = true;
        if (AutoSave) Flush();
        Changed?.Invoke();
    }

    public void Flush()
    {
        if (!_dirty) return;
        JsonStore.Save(_path, _data);
        _dirty = false;
    }
}

/// <summary>What one paste step needs from the operating system. Lets the sequencing logic be tested without Windows.</summary>
public interface IPasteTarget
{
    /// <summary>Puts the item on the clipboard. Throws when the clipboard is busy or the item can't be written.</summary>
    Task SetClipboardAsync(ClipItem item);
    /// <summary>Brings the target app back to the front; false if it is gone.</summary>
    bool FocusTarget();
    /// <summary>True while the target app is still the foreground window.</summary>
    bool TargetInFront();
    void PressPaste();
    void PressEnter();
    Task DelayAsync(int ms);
}

public sealed record PasteProgress(int Done, int Total, string Message);
public sealed record PasteOutcome(int Pasted, int Total, int? StoppedAt, string? Error)
{
    public bool Complete => StoppedAt == null && Pasted == Total;
}

/// <summary>
/// Pastes deck items one after another. The clipboard holds one item at a time, so each step is:
/// put item N on the clipboard, focus the target, press Ctrl+V, wait for the app to read it, check the target is still in front.
/// It stops (never skips) at the first failure and reports the item number, so nothing is lost silently.
/// </summary>
public sealed class DeckPaster
{
    readonly IPasteTarget _target;
    public int DelayMs { get; set; } = 350;
    public bool EnterBetweenItems { get; set; } = true;
    public int ClipboardRetries { get; set; } = 4;

    public DeckPaster(IPasteTarget target) => _target = target;

    public async Task<PasteOutcome> PasteAsync(IReadOnlyList<ClipItem> items, IProgress<PasteProgress>? progress = null, CancellationToken cancel = default)
    {
        var total = items.Count;
        if (total == 0) return new PasteOutcome(0, 0, 0, "The deck is empty.");
        if (!_target.FocusTarget()) return new PasteOutcome(0, total, 0, "There is no app to paste into. Click where the items should go, then try again.");
        await _target.DelayAsync(Math.Min(DelayMs, 200));

        for (var i = 0; i < total; i++)
        {
            if (cancel.IsCancellationRequested) return new PasteOutcome(i, total, i, $"Stopped before item {i + 1}.");
            if (!_target.TargetInFront())
                return new PasteOutcome(i, total, i, $"Stopped before item {i + 1} of {total}: the app you were pasting into is no longer in front.");
            progress?.Report(new PasteProgress(i, total, $"Pasting {i + 1} of {total}…"));

            Exception? last = null;
            for (var attempt = 0; attempt <= ClipboardRetries; attempt++)
            {
                try { await _target.SetClipboardAsync(items[i]); last = null; break; }
                catch (Exception ex) { last = ex; await _target.DelayAsync(100); }
            }
            if (last != null) return new PasteOutcome(i, total, i, $"Stopped at item {i + 1} of {total}: {last.Message}");

            _target.PressPaste();
            await _target.DelayAsync(DelayMs);
            if (EnterBetweenItems && i < total - 1 && items[i].Kind != ClipKind.Image && items[i + 1].Kind != ClipKind.Image)
            {
                _target.PressEnter();
                await _target.DelayAsync(60);
            }
        }
        progress?.Report(new PasteProgress(total, total, $"Pasted {total} item{(total == 1 ? "" : "s")}."));
        return new PasteOutcome(total, total, null, null);
    }

    /// <summary>Fallback when automatic pasting isn't reliable: every text, link and file path joined in order, plus how many images were left out.</summary>
    public static (string Text, int ImagesSkipped) CombineAsText(IEnumerable<ClipItem> items, string separator = "\r\n")
    {
        var parts = new List<string>();
        var skipped = 0;
        foreach (var i in items)
        {
            if (i.Kind == ClipKind.Image) { skipped++; continue; }
            if (i.Kind == ClipKind.Files) parts.AddRange(i.Files ?? new());
            else if (!string.IsNullOrEmpty(i.Text)) parts.Add(i.Text);
        }
        return (string.Join(separator, parts), skipped);
    }
}

/// <summary>Finds shortcut clashes before Ledge registers its global shortcuts.</summary>
public static class HotkeyConflicts
{
    /// <summary>Widely used shortcuts that a global hotkey would take away from other apps.</summary>
    static readonly Dictionary<string, string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ctrl+Shift+C"] = "browser developer tools and terminal copy",
        ["Ctrl+Shift+V"] = "paste as plain text in browsers, Office and terminals",
        ["Ctrl+Shift+D"] = "bookmark all tabs in browsers",
        ["Ctrl+Shift+N"] = "new private window in browsers, new folder in File Explorer",
        ["Ctrl+Shift+T"] = "reopen closed tab in browsers",
        ["Ctrl+Shift+Esc"] = "Task Manager",
        ["Ctrl+Shift+S"] = "Save As in many apps",
        ["Ctrl+Shift+Z"] = "redo in many apps",
        ["Ctrl+Shift+P"] = "command palette in code editors, private window in Firefox",
        ["Ctrl+Shift+I"] = "browser developer tools",
        ["Ctrl+Shift+J"] = "browser console",
        ["Ctrl+Shift+Tab"] = "previous tab",
        ["Win+V"] = "Windows clipboard history",
        ["Win+Shift+S"] = "Windows screenshot tool",
        ["Ctrl+Alt+Delete"] = "Windows security screen",
    };

    /// <summary>Canonical form ("Ctrl+Alt+Shift+Win+Key") so different spellings compare equal.</summary>
    public static string Normalize(string hotkey)
    {
        if (!HotkeyParser.TryParse(hotkey, out var mods, out _)) return hotkey.Trim();
        var key = hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Last();
        key = key.Length == 1 ? key.ToUpperInvariant() : char.ToUpperInvariant(key[0]) + key[1..].ToLowerInvariant();
        var parts = new List<string>();
        if ((mods & HotkeyParser.ModControl) != 0) parts.Add("Ctrl");
        if ((mods & HotkeyParser.ModAlt) != 0) parts.Add("Alt");
        if ((mods & HotkeyParser.ModShift) != 0) parts.Add("Shift");
        if ((mods & HotkeyParser.ModWin) != 0) parts.Add("Win");
        parts.Add(key);
        return string.Join("+", parts);
    }

    /// <summary>Returns a warning for a shortcut that other apps commonly use, or null.</summary>
    public static string? CommonUse(string hotkey)
    {
        var n = Normalize(hotkey);
        foreach (var (k, v) in Common)
            if (Normalize(k).Equals(n, StringComparison.OrdinalIgnoreCase)) return v;
        return null;
    }

    /// <summary>Pairs of named shortcuts that are the same key combination (empty ones are ignored).</summary>
    public static List<(string A, string B, string Hotkey)> Duplicates(IEnumerable<(string Name, string Hotkey)> hotkeys)
    {
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dups = new List<(string, string, string)>();
        foreach (var (name, hk) in hotkeys)
        {
            if (string.IsNullOrWhiteSpace(hk)) continue;
            var n = Normalize(hk);
            if (seen.TryGetValue(n, out var other)) dups.Add((other, name, n));
            else seen[n] = name;
        }
        return dups;
    }
}
