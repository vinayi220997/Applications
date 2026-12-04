namespace Ledge.Core;

public enum IslandOrientation { Horizontal, Vertical }
public enum IslandSnap { Free, Edge, Corner }

/// <summary>A rectangle in physical screen pixels (kept free of UI types so the geometry can be unit tested).</summary>
public readonly record struct Box(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
    public double CenterX => X + W / 2;
    public double CenterY => Y + H / 2;
    public Box At(double x, double y) => this with { X = x, Y = y };
}

/// <summary>
/// Geometry for the floating island: keeping it on screen, snapping to the nearest edge or corner,
/// keeping its place when the orientation or size changes, and saving its place independent of resolution.
/// </summary>
public static class IslandGeometry
{
    /// <summary>Gap kept between a snapped island and the screen edge.</summary>
    public const double Margin = 8;

    /// <summary>Moves the island so it is fully inside the work area (if it's bigger than the area, its top-left stays visible).</summary>
    public static Box Clamp(Box island, Box work)
    {
        var x = Math.Min(Math.Max(island.X, work.X), Math.Max(work.X, work.Right - island.W));
        var y = Math.Min(Math.Max(island.Y, work.Y), Math.Max(work.Y, work.Bottom - island.H));
        return island.At(x, y);
    }

    /// <summary>Where the island should rest for a snap mode: Free only keeps it on screen; Edge moves it to the nearest edge; Corner to the nearest corner.</summary>
    public static Box Snap(Box island, Box work, IslandSnap mode, double margin = Margin)
    {
        var c = Clamp(island, work);
        if (mode == IslandSnap.Free) return c;
        var left = work.X + margin;
        var right = work.Right - c.W - margin;
        var top = work.Y + margin;
        var bottom = work.Bottom - c.H - margin;
        var nearLeft = c.CenterX - work.X <= work.Right - c.CenterX;
        var nearTop = c.CenterY - work.Y <= work.Bottom - c.CenterY;
        if (mode == IslandSnap.Corner)
            return Clamp(c.At(nearLeft ? left : right, nearTop ? top : bottom), work);

        // nearest single edge; the other coordinate stays where the user put it
        var dl = c.X - work.X; var dr = work.Right - c.Right; var dt = c.Y - work.Y; var db = work.Bottom - c.Bottom;
        var min = Math.Min(Math.Min(dl, dr), Math.Min(dt, db));
        var snapped = min == db ? c.At(c.X, bottom) : min == dt ? c.At(c.X, top) : min == dl ? c.At(left, c.Y) : c.At(right, c.Y);
        return Clamp(snapped, work);
    }

    /// <summary>Saved place: the island's centre as a fraction of the work area (0..1), so it survives resolution and scaling changes.</summary>
    public static (double Fx, double Fy) ToFraction(Box island, Box work) =>
        (work.W <= 0 ? 0.5 : Math.Clamp((island.CenterX - work.X) / work.W, 0, 1),
         work.H <= 0 ? 0.5 : Math.Clamp((island.CenterY - work.Y) / work.H, 0, 1));

    /// <summary>Places an island of the given size with its centre at a saved fraction, kept on screen.</summary>
    public static Box FromFraction(double fx, double fy, double w, double h, Box work) =>
        Clamp(new Box(work.X + Math.Clamp(fx, 0, 1) * work.W - w / 2, work.Y + Math.Clamp(fy, 0, 1) * work.H - h / 2, w, h), work);

    /// <summary>
    /// New rectangle after a size change (orientation switch, tools coming and going): keeps the centre where it was,
    /// or for an island resting on an edge or corner, keeps it against that edge or corner.
    /// </summary>
    public static Box Resize(Box island, double w, double h, Box work, IslandSnap mode)
    {
        var centred = Clamp(new Box(island.CenterX - w / 2, island.CenterY - h / 2, w, h), work);
        if (mode == IslandSnap.Free) return centred;
        // stay attached to whichever edges the old island touched
        var touchesRight = Math.Abs(work.Right - island.Right) <= Margin + 1;
        var touchesBottom = Math.Abs(work.Bottom - island.Bottom) <= Margin + 1;
        var touchesLeft = Math.Abs(island.X - work.X) <= Margin + 1;
        var touchesTop = Math.Abs(island.Y - work.Y) <= Margin + 1;
        var x = touchesRight ? work.Right - w - Margin : touchesLeft ? work.X + Margin : centred.X;
        var y = touchesBottom ? work.Bottom - h - Margin : touchesTop ? work.Y + Margin : centred.Y;
        return Snap(new Box(x, y, w, h), work, mode);
    }

    /// <summary>Ease-out path for snap/restore animations: point at step <paramref name="t"/> (0..1).</summary>
    public static (double X, double Y) Ease(double x0, double y0, double x1, double y1, double t)
    {
        t = Math.Clamp(t, 0, 1);
        var e = 1 - Math.Pow(1 - t, 3);
        return (x0 + (x1 - x0) * e, y0 + (y1 - y0) * e);
    }

    /// <summary>True when the pointer moved far enough to count as a drag rather than a click.</summary>
    public static bool IsDrag(double dx, double dy, double threshold = 4) => dx * dx + dy * dy >= threshold * threshold;
}

/// <summary>
/// The island's two independent "out of the way" modes. Hide only fades the island (same size, place and shape) and
/// reveals it after the pointer rests on it; Minimize swaps it for a small circle. Neither changes the other.
/// </summary>
public sealed class IslandVisibility
{
    readonly IClock _clock;
    DateTime? _hoverSince, _leftSince;
    bool _revealed;

    public IslandVisibility(IClock? clock = null) => _clock = clock ?? SystemClock.Instance;

    public bool Hidden { get; private set; }
    public bool Minimized { get; private set; }
    /// <summary>After a reveal, fade back once the pointer has been away this long (false: stay visible until hidden again).</summary>
    public bool AutoTransparency { get; set; } = true;
    public TimeSpan RevealAfter { get; set; } = TimeSpan.FromSeconds(3);
    public TimeSpan FadeAfter { get; set; } = TimeSpan.FromSeconds(3);
    public event Action? Changed;

    /// <summary>True when a hidden island is currently faded (not revealed).</summary>
    public bool IsFaded => Hidden && !_revealed;

    public void SetHidden(bool on)
    {
        if (Hidden == on) return;
        Hidden = on; _revealed = false; _hoverSince = _leftSince = null;
        Changed?.Invoke();
    }

    public void SetMinimized(bool on)
    {
        if (Minimized == on) return;
        Minimized = on;
        Changed?.Invoke();
    }

    public void PointerEntered() { _hoverSince = _clock.Now; _leftSince = null; }
    public void PointerExited() { _leftSince = _clock.Now; _hoverSince = null; }

    /// <summary>A click on a faded island reveals it (the click is not passed to the tool underneath).</summary>
    public bool Click()
    {
        if (!IsFaded) return false;
        Reveal();
        return true;
    }

    void Reveal()
    {
        _revealed = true;
        if (!AutoTransparency) { Hidden = false; } // reveal ends Hide mode when automatic transparency is off
        Changed?.Invoke();
    }

    /// <summary>Call regularly (e.g. 4× a second): applies the hover reveal and the fade-back timers.</summary>
    public void Tick()
    {
        if (!Hidden) return;
        var now = _clock.Now;
        if (!_revealed && _hoverSince is { } h && now - h >= RevealAfter) { _hoverSince = null; Reveal(); }
        else if (_revealed && AutoTransparency && _leftSince is { } l && now - l >= FadeAfter) { _leftSince = null; _revealed = false; Changed?.Invoke(); }
    }
}
