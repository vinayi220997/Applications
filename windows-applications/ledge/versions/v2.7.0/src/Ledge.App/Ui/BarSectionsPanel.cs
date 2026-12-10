using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Ledge.Core;

namespace Ledge.App.Ui;

/// <summary>
/// Lays out the bar's sections (tools, then date + More) by their Position (Left/Center/Right) and Width (Hug/Fill)
/// settings. Sections never overlap or leave the bar: a section with more buttons than room scrolls (sideways on a
/// horizontal bar, up/down on a vertical one, with the mouse wheel either way).
/// </summary>
public sealed class BarSectionsPanel : Panel
{
    readonly bool _vertical;
    readonly BarSectionLayout[] _layouts;
    BarSectionMath.Slot[] _slots = Array.Empty<BarSectionMath.Slot>();
    List<double> _desired = new();

    /// <summary>The slots of the last layout, in section order (for tests).</summary>
    public IReadOnlyList<BarSectionMath.Slot> Slots => _slots;
    public bool IsVertical => _vertical;

    public BarSectionsPanel(bool vertical, params BarSectionLayout[] layouts)
    {
        _vertical = vertical;
        _layouts = layouts.Select(l => l.Clone()).ToArray();
    }

    /// <summary>Wraps a section's buttons in a scroller along the bar; the buttons sit at the start, middle or end of a
    /// Fill section according to its position.</summary>
    public static ScrollViewer Section(Control content, bool vertical, BarSectionLayout layout)
    {
        if (vertical)
            content.VerticalAlignment = layout.Position switch { SectionPosition.Center => VerticalAlignment.Center, SectionPosition.Right => VerticalAlignment.Bottom, _ => VerticalAlignment.Top };
        else
            content.HorizontalAlignment = layout.Position switch { SectionPosition.Center => HorizontalAlignment.Center, SectionPosition.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Left };
        var sv = new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = vertical ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        if (!vertical)
            // the wheel scrolls a horizontal bar sideways
            sv.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) =>
            {
                if (sv.Extent.Width <= sv.Viewport.Width + 0.5) return;
                var d = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
                sv.Offset = new Vector(Math.Clamp(sv.Offset.X - d * 48, 0, sv.Extent.Width - sv.Viewport.Width), 0);
                e.Handled = true;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        return sv;
    }

    double Main(Size s) => _vertical ? s.Height : s.Width;
    double Cross(Size s) => _vertical ? s.Width : s.Height;
    Size Make(double main, double cross) => _vertical ? new Size(cross, main) : new Size(main, cross);

    protected override Size MeasureOverride(Size availableSize)
    {
        var kids = Children.ToList();
        var cross = Cross(availableSize);
        foreach (var c in kids) c.Measure(Make(double.PositiveInfinity, cross));
        var desired = kids.Select(c => Main(c.DesiredSize)).ToList();
        _desired = desired;
        var length = Main(availableSize);
        if (!double.IsFinite(length)) length = desired.Sum();
        _slots = BarSectionMath.Layout(length, desired, Layouts(kids.Count));
        for (var i = 0; i < kids.Count; i++) kids[i].Measure(Make(_slots[i].Size, cross));
        var crossDesired = kids.Count == 0 ? 0 : kids.Max(c => Cross(c.DesiredSize));
        return Make(length, double.IsFinite(cross) ? Math.Min(cross, crossDesired) : crossDesired);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var kids = Children.ToList();
        // the content lengths measured before they were fitted into slots
        var desired = _desired.Count == kids.Count ? _desired : kids.Select(c => Main(c.DesiredSize)).ToList();
        _slots = BarSectionMath.Layout(Main(finalSize), desired, Layouts(kids.Count));
        for (var i = 0; i < kids.Count; i++)
        {
            kids[i].Measure(Make(_slots[i].Size, Cross(finalSize)));
            var r = _vertical ? new Rect(0, _slots[i].Start, finalSize.Width, _slots[i].Size) : new Rect(_slots[i].Start, 0, _slots[i].Size, finalSize.Height);
            kids[i].Arrange(r);
        }
        return finalSize;
    }

    BarSectionLayout[] Layouts(int n) => Enumerable.Range(0, n).Select(i => i < _layouts.Length ? _layouts[i] : new BarSectionLayout()).ToArray();
}
