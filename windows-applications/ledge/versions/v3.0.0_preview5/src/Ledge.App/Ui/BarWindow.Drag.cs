using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Ledge.Core;

namespace Ledge.App.Ui;

/// <summary>3.0 (F4): drag a tool on the docked bar (or Alt+drag, also on the island) to another place or space (saved per profile).</summary>
public sealed partial class BarWindow
{
    Control? _toolDragControl;
    string? _toolDragId;
    Point _toolDragStart;
    bool _toolDragging;

    /// <summary>The control on the bar for a tool (for tests).</summary>
    public Control? ItemControlFor(string id) => _items.FirstOrDefault(x => x.Key.Id == id).Value.Container;

    public Button? ItemButtonFor(string id) => _items.FirstOrDefault(x => x.Key.Id == id).Value.Button;

    void InitBarDrag()
    {
        AddHandler(PointerPressedEvent, OnDragPress, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnDragMove, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnDragRelease, RoutingStrategies.Tunnel);
    }

    /// <summary>The bar item id (tool id or the All tools button) a control on the bar belongs to, and that control.</summary>
    (string Id, Control Control)? BarItemAt(Visual? v)
    {
        for (; v != null; v = v.GetVisualParent())
        {
            if (v is not Control c) continue;
            foreach (var (sill, it) in _items)
                if (it.Container == c) return (sill.Id, c);
            if (c is Button b && Avalonia.Automation.AutomationProperties.GetName(b) == "All tools" && b.FindAncestorOfType<SpaceScroller>() != null) return (BarProfile.AllToolsItem, c);
            if (c is SpaceScroller) return null;
        }
        return null;
    }

    bool _toolDragAlt;

    void OnDragPress(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        // a plain drag works on the docked bar (on the island a plain drag moves the island; use Alt there)
        if (!alt && Island) return;
        if (BarItemAt(e.Source as Visual) is not { } hit) return;
        // only on the island does Alt take the press (so the island doesn't move); on the docked bar a press is never
        // taken, so a click always opens the tool even if Windows reports Alt as still held
        var take = alt && Island;
        _toolDragId = hit.Id; _toolDragControl = hit.Control; _toolDragStart = e.GetPosition(this); _toolDragging = false; _toolDragAlt = take;
        if (take) { e.Pointer.Capture(_root); e.Handled = true; }
    }

    void OnDragMove(object? sender, PointerEventArgs e)
    {
        if (_toolDragId == null || _toolDragControl == null) return;
        if (!_toolDragAlt && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { EndToolDrag(); return; }
        var p = e.GetPosition(this);
        if (!_toolDragging && Math.Abs(p.X - _toolDragStart.X) + Math.Abs(p.Y - _toolDragStart.Y) < 8) return;
        _toolDragging = true;
        _toolDragControl.Opacity = 0.45;
        Cursor = new Cursor(StandardCursorType.DragMove);
        e.Handled = true;
    }

    void EndToolDrag()
    {
        if (_toolDragControl != null) { _toolDragControl.Opacity = 1; foreach (var v in _toolDragControl.GetSelfAndVisualDescendants().OfType<Control>()) ToolTip.SetIsOpen(v, false); }
        _toolDragId = null; _toolDragControl = null; _toolDragging = false;
        Cursor = Cursor.Default;
    }

    void OnDragRelease(object? sender, PointerReleasedEventArgs e)
    {
        if (_toolDragId == null) return;
        var id = _toolDragId; var moved = _toolDragging; var alt = _toolDragAlt;
        EndToolDrag();
        var target = moved ? DropTargetAt(e.GetPosition(this)) : null;
        if (alt) { e.Pointer.Capture(null); e.Handled = true; }
        // a plain drag lets the tool's button finish its own press (it doesn't click: the pointer is no longer over it);
        // a plain click opens the tool as usual. The bar is rebuilt after this event, not during it.
        if (target is { } t) Avalonia.Threading.Dispatcher.UIThread.Post(() => U.Safe(() => DropTool(id, t.Space, t.Index)));
    }

    /// <summary>The space and place (index in its item list) under a point of the bar window.</summary>
    public (BarSpaceDef Space, int Index)? DropTargetAt(Point p)
    {
        if (Row == null) return null;
        foreach (var sc in Row.Children.OfType<SpaceScroller>())
        {
            if (sc.Space is not { } space || sc.TranslatePoint(new Point(0, 0), this) is not { } o) continue;
            if (!new Rect(o, sc.Bounds.Size).Contains(p)) continue;
            if (sc.Strip is { } strip)
                foreach (var child in strip.Children)
                {
                    if (!child.IsVisible || BarItemAt(child) is not { } item || item.Control != child) continue;
                    if (child.TranslatePoint(new Point(child.Bounds.Width / 2, child.Bounds.Height / 2), this) is not { } mid) continue;
                    if ((Vertical ? p.Y < mid.Y : p.X < mid.X) && space.Items.IndexOf(item.Id) is var i && i >= 0) return (space, i);
                }
            return (space, space.Items.Count);
        }
        return null;
    }

    /// <summary>Moves a bar item into a space at a place (same space = reorder) and saves. A tool from All tools is pinned there.</summary>
    public static bool DropTool(string id, BarSpaceDef to, int index)
    {
        var st = AppHost.Settings;
        var p = st.CurrentProfile;
        var from = p.Spaces.FirstOrDefault(x => !x.Hidden && x.Items.Contains(id)) ?? p.SpaceOf(id);
        bool changed;
        if (from != null) changed = p.MoveItem(id, from, to, index);
        else
        {
            to.Items.Insert(Math.Clamp(index, 0, to.Items.Count), id);
            if (!st.EnabledSills.Contains(id)) st.EnabledSills.Add(id);
            changed = true;
        }
        if (!changed) return false;
        if (st.OneToolPerProfile) foreach (var sp in p.Spaces.Where(x => x != to)) sp.Items.Remove(id);
        AppHost.SaveSettings();
        Toast.Show(from == to ? "Moved. The new order is saved for this profile." : $"Moved to {to.Name}.", seconds: 2);
        return true;
    }
}
