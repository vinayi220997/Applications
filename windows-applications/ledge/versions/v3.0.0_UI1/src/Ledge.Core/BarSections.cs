namespace Ledge.Core;

/// <summary>
/// Places the bar's parts along its length (2.8): the profile space (pinned at the start of the row), the profile's
/// spaces, and More (pinned at the very end of the bar). Nothing overlaps or leaves the bar; when the spaces are
/// longer than the room, the long ones get less room and scroll inside themselves. The bar never scrolls as a whole.
/// </summary>
public static class BarRowMath
{
    public readonly record struct Slot(double Start, double Size)
    {
        public double End => Start + Size;
    }

    /// <param name="length">Length of the bar (width of a horizontal bar, height of a side bar).</param>
    /// <param name="start">Length of the pinned start part (profile space; 0 when hidden).</param>
    /// <param name="end">Length of the pinned end part (More; 0 when hidden).</param>
    /// <param name="spaces">How long each space's tools want to be.</param>
    /// <param name="fill">Which spaces are Fill (ignored where the caller forces Hug, e.g. the floating island).</param>
    /// <param name="position">Where the row (profile space + spaces) sits when nothing fills the bar.</param>
    /// <returns>Slots: [0] = start part, [1..n] = spaces, [n+1] = end part.</returns>
    public static Slot[] Layout(double length, double start, double end, IReadOnlyList<double> spaces, IReadOnlyList<bool> fill, SectionPosition position, double minSize = 40)
    {
        var n = spaces.Count;
        static double Clean(double d) => double.IsFinite(d) ? Math.Max(0, d) : 0;
        var want = spaces.Select(Clean).ToArray();
        start = Clean(start); end = Clean(end);
        length = double.IsFinite(length) ? Math.Max(0, length) : start + end + want.Sum();
        var a = Math.Min(start, length);
        var e = Math.Min(end, length - a);
        var avail = length - a - e;
        var size = new double[n];
        var overflow = want.Sum() > avail + 0.01;
        if (!overflow)
        {
            Array.Copy(want, size, n);
            var fills = Enumerable.Range(0, n).Where(i => fill[i]).ToList();
            var free = avail - want.Sum();
            foreach (var i in fills) size[i] += free / fills.Count;
        }
        else if (n > 0)
        {
            // short spaces keep their whole length (smallest first); the long ones share what's left and scroll
            var floor = Math.Min(minSize, avail / n);
            var remaining = avail;
            var open = Enumerable.Range(0, n).ToList();
            bool changed;
            do
            {
                changed = false;
                var share = remaining / Math.Max(1, open.Count);
                foreach (var i in open.OrderBy(i => want[i]).ToList())
                    if (want[i] <= share) { size[i] = want[i]; remaining -= want[i]; open.Remove(i); changed = true; break; }
            } while (changed && open.Count > 0);
            foreach (var i in open) size[i] = Math.Max(floor, remaining / open.Count);
            var over = size.Sum() - avail;
            while (over > 0.01)
            {
                var big = Array.IndexOf(size, size.Max());
                var cut = Math.Min(over, size[big]);
                size[big] -= cut; over -= cut;
                if (size[big] <= 0 && size.All(x => x <= 0)) break;
            }
        }

        var used = a + size.Sum();
        var row = length - e; // More is pinned after the row
        double x = 0;
        if (!overflow && !fill.Take(n).Any(f => f))
            x = position switch { SectionPosition.Center => (row - used) / 2, SectionPosition.Right => row - used, _ => 0 };
        x = Math.Max(0, x);
        var slots = new Slot[n + 2];
        slots[0] = new Slot(x, a); x += a;
        for (var i = 0; i < n; i++) { slots[i + 1] = new Slot(x, size[i]); x += size[i]; }
        slots[n + 1] = new Slot(length - e, e);
        return slots;
    }

    /// <summary>True when slots overlap or leave the bar (for tests).</summary>
    public static bool Bad(IReadOnlyList<Slot> slots, double length, double eps = 0.5)
    {
        for (var i = 0; i < slots.Count; i++)
        {
            if (slots[i].Size < -eps || (slots[i].Size > eps && (slots[i].Start < -eps || slots[i].End > length + eps))) return true;
            for (var j = i + 1; j < slots.Count; j++)
                if (slots[i].Size > eps && slots[j].Size > eps && slots[i].Start < slots[j].End - eps && slots[j].Start < slots[i].End - eps) return true;
        }
        return false;
    }
}
