namespace Ledge.Core;

/// <summary>
/// Remembers when each tool was last used, so the bar can bring recently used tools to the front for a while
/// and send them back to the background when they've been idle. Every use resets that tool's timer.
/// </summary>
public sealed class ActivityTracker
{
    readonly IClock _clock;
    readonly Dictionary<string, DateTime> _lastUse = new();

    public ActivityTracker(IClock? clock = null) => _clock = clock ?? SystemClock.Instance;

    /// <summary>How long a tool stays in front after its last use.</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(10);
    public event Action<string>? Used;

    public void Touch(string id)
    {
        _lastUse[id] = _clock.Now;
        Used?.Invoke(id);
    }

    public void Forget(string id) => _lastUse.Remove(id);

    public DateTime? LastUse(string id) => _lastUse.TryGetValue(id, out var t) ? t : null;

    public bool IsActive(string id) => Remaining(id) > TimeSpan.Zero;

    /// <summary>Time left before the tool goes back to the background (zero when idle).</summary>
    public TimeSpan Remaining(string id)
    {
        if (!_lastUse.TryGetValue(id, out var t)) return TimeSpan.Zero;
        var left = t + Window - _clock.Now;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>Share of the window left, 1 just after use, 0 when idle (for the small timer line).</summary>
    public double Fraction(string id) => Window <= TimeSpan.Zero ? 0 : Remaining(id).TotalSeconds / Window.TotalSeconds;

    /// <summary>Active tools, most recently used first.</summary>
    public IReadOnlyList<string> Active() =>
        _lastUse.Where(kv => kv.Value + Window > _clock.Now).OrderByDescending(kv => kv.Value).Select(kv => kv.Key).ToList();
}

/// <summary>Decides where each tool goes on the smart bar.</summary>
public static class SmartLayout
{
    public sealed record Plan(IReadOnlyList<string> Active, IReadOnlyList<string> Pinned, IReadOnlyList<string> Background);

    /// <param name="enabled">Tools switched on, in the user's order.</param>
    /// <param name="pinned">Tools the user keeps on the bar.</param>
    /// <param name="recent">Recently used tools, most recent first.</param>
    /// <param name="live">Tools that are doing something right now (music playing, timer running…).</param>
    /// <param name="maxActive">Cap on the "in use" section so it never takes over the bar.</param>
    public static Plan Arrange(IReadOnlyList<string> enabled, ICollection<string> pinned, IReadOnlyList<string> recent, ICollection<string> live, int maxActive = 6)
    {
        var active = new List<string>();
        foreach (var id in recent.Concat(enabled.Where(live.Contains)))
            if (enabled.Contains(id) && !pinned.Contains(id) && !active.Contains(id) && active.Count < maxActive) active.Add(id);
        var pins = enabled.Where(pinned.Contains).ToList();
        var bg = enabled.Where(id => !pins.Contains(id) && !active.Contains(id)).ToList();
        return new Plan(active, pins, bg);
    }

    /// <summary>Clipboard items for the bar: copied within the time window (0 = no time limit), newest first; pinned items always qualify.</summary>
    public static IReadOnlyList<ClipItem> RecentClips(IEnumerable<ClipItem> items, DateTime now, int minutes, int max) =>
        items.Where(i => i.Pinned || minutes <= 0 || now - i.Copied < TimeSpan.FromMinutes(minutes))
             .OrderByDescending(i => i.Copied).Take(Math.Max(0, max)).ToList();
}
