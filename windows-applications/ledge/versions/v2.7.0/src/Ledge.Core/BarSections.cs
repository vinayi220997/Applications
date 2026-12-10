namespace Ledge.Core;

/// <summary>
/// Places the bar's two sections (tools, date + More) along the bar so they never overlap and never leave the bar.
/// Each section gets a slot [Start, Start + Size); a section whose content is longer than its slot scrolls.
/// </summary>
public static class BarSectionMath
{
    public readonly record struct Slot(double Start, double Size)
    {
        public double End => Start + Size;
    }

    /// <param name="length">Length of the bar (width of a horizontal bar, height of a vertical one).</param>
    /// <param name="desired">How long each section's content wants to be, in section order (tools first).</param>
    /// <param name="layouts">Position and width setting of each section, same order.</param>
    /// <param name="minSize">A section never gets less than this (so it can't disappear), unless the bar is too short for that.</param>
    public static Slot[] Layout(double length, IReadOnlyList<double> desired, IReadOnlyList<BarSectionLayout> layouts, double minSize = 40)
    {
        var n = desired.Count;
        var slots = new Slot[n];
        if (n == 0) return slots;
        length = double.IsFinite(length) ? Math.Max(0, length) : desired.Sum();
        var want = desired.Select(d => double.IsFinite(d) ? Math.Max(0, d) : 0).ToArray();
        var size = new double[n];

        // 1. sizes: everyone gets what it wants when that fits; otherwise the short sections keep their length
        // and the long ones share what is left (they scroll)
        if (want.Sum() <= length)
        {
            Array.Copy(want, size, n);
            var fill = Enumerable.Range(0, n).Where(i => layouts[i].Width == SectionWidth.Fill).ToList();
            var free = length - want.Sum();
            foreach (var i in fill) size[i] += free / fill.Count;
        }
        else
        {
            var floor = Math.Min(minSize, length / n);
            var remaining = length;
            var open = Enumerable.Range(0, n).ToList();
            // give sections that fit in an equal share their whole length, smallest first
            bool changed;
            do
            {
                changed = false;
                var share = remaining / Math.Max(1, open.Count);
                foreach (var i in open.OrderBy(i => want[i]).ToList())
                    if (want[i] <= share) { size[i] = want[i]; remaining -= want[i]; open.Remove(i); changed = true; break; }
            } while (changed && open.Count > 0);
            foreach (var i in open) size[i] = Math.Max(floor, remaining / open.Count);
            // a floor can push the total past the bar: take it back from the largest
            var over = size.Sum() - length;
            if (over > 0) { var big = Array.IndexOf(size, size.Max()); size[big] = Math.Max(0, size[big] - over); }
        }

        // 2. places: Left sections packed from the start, Right ones from the end, Center ones centred between them
        int Rank(int i) => (int)layouts[i].Position;
        var order = Enumerable.Range(0, n).OrderBy(Rank).ThenBy(i => i).ToList();
        var left = order.Where(i => layouts[i].Position == SectionPosition.Left).ToList();
        var center = order.Where(i => layouts[i].Position == SectionPosition.Center).ToList();
        var right = order.Where(i => layouts[i].Position == SectionPosition.Right).ToList();
        double x = 0;
        foreach (var i in left) { slots[i] = new Slot(x, size[i]); x += size[i]; }
        var leftEnd = x;
        var rightLen = right.Sum(i => size[i]);
        var rightStart = length - rightLen;
        var centerLen = center.Sum(i => size[i]);
        var cx = (length - centerLen) / 2;
        cx = Math.Min(cx, rightStart - centerLen);
        cx = Math.Max(cx, leftEnd);
        foreach (var i in center) { slots[i] = new Slot(cx, size[i]); cx += size[i]; }
        x = Math.Max(rightStart, cx);
        foreach (var i in right) { slots[i] = new Slot(x, size[i]); x += size[i]; }
        return slots;
    }

    /// <summary>True when the slots overlap or leave the bar (for tests).</summary>
    public static bool Bad(Slot[] slots, double length, double eps = 0.5)
    {
        for (var i = 0; i < slots.Length; i++)
        {
            if (slots[i].Start < -eps || slots[i].End > length + eps || slots[i].Size < -eps) return true;
            for (var j = i + 1; j < slots.Length; j++)
                if (slots[i].Start < slots[j].End - eps && slots[j].Start < slots[i].End - eps) return true;
        }
        return false;
    }
}
