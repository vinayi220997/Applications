namespace Ledge.Core;

/// <summary>One searchable setting: a card on a Settings page (or the page itself when Title is the page title).</summary>
public sealed record SettingsSearchEntry(string PageId, string PageTitle, string Title, string Description = "", string Section = "");

/// <summary>"Find a setting" for the Windows 11 style Settings window (2.6.0_UI1).</summary>
public static class SettingsSearch
{
    /// <summary>Entries matching every word of <paramref name="query"/>, best first: title starts with the query, a title
    /// word starts with it, title contains it, then page/section/description matches. Duplicates (same page + title) are dropped.</summary>
    public static List<SettingsSearchEntry> Find(IEnumerable<SettingsSearchEntry> entries, string? query, int max = 12)
    {
        var q = (query ?? "").Trim();
        if (q.Length == 0) return new();
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var scored = new List<(SettingsSearchEntry E, int Score, int Order)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var order = 0;
        foreach (var e in entries)
        {
            order++;
            if (string.IsNullOrWhiteSpace(e.Title)) continue;
            if (!seen.Add(e.PageId + "\u0001" + e.Title)) continue;
            var hay = $"{e.Title} {e.Description} {e.PageTitle} {e.Section}";
            if (!words.All(w => hay.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
            scored.Add((e, Score(e, q, words), order));
        }
        return scored.OrderByDescending(x => x.Score).ThenBy(x => x.Order).Take(Math.Max(0, max)).Select(x => x.E).ToList();
    }

    static int Score(SettingsSearchEntry e, string q, string[] words)
    {
        var s = 0;
        if (e.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase)) s += 100;
        else if (e.Title.Split(' ', '-', '&', '(', '/').Any(t => t.StartsWith(q, StringComparison.OrdinalIgnoreCase))) s += 70;
        else if (e.Title.Contains(q, StringComparison.OrdinalIgnoreCase)) s += 50;
        s += words.Count(w => e.Title.Contains(w, StringComparison.OrdinalIgnoreCase)) * 10;
        if (e.Title == e.PageTitle) s += 5;   // the page itself ranks just above its own cards with the same score
        if (e.PageTitle.Contains(q, StringComparison.OrdinalIgnoreCase)) s += 3;
        return s;
    }
}
