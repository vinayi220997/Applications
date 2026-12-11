using Avalonia.Styling;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>
/// The bar's row (2.8): child 0 = profile space (pinned at the start of the row), children 1..n = the profile's spaces,
/// last child = the end part with More (pinned at the very end). Sizes come from <see cref="BarRowMath"/>: nothing
/// overlaps, the bar itself never scrolls, a space with more tools than room scrolls inside itself.
/// </summary>
public sealed class BarRowPanel : Panel
{
    readonly bool _vertical;
    readonly bool[] _fill;
    readonly SectionPosition _position;
    readonly bool _stretch;
    BarRowMath.Slot[] _slots = Array.Empty<BarRowMath.Slot>();
    List<double> _desired = new();

    /// <param name="stretch">Docked bar: the row is as long as the bar. Floating island: as long as its content (up to the room it gets).</param>
    public BarRowPanel(bool vertical, IEnumerable<bool> fill, SectionPosition position, bool stretch)
    {
        _vertical = vertical; _fill = fill.ToArray(); _position = position; _stretch = stretch;
    }

    /// <summary>Slots of the last layout: [0] profile space, [1..n] spaces, [n+1] More (for tests).</summary>
    public IReadOnlyList<BarRowMath.Slot> Slots => _slots;
    public bool IsVertical => _vertical;

    double Main(Size s) => _vertical ? s.Height : s.Width;
    double Cross(Size s) => _vertical ? s.Width : s.Height;
    Size Make(double main, double cross) => _vertical ? new Size(cross, main) : new Size(main, cross);

    BarRowMath.Slot[] Compute(double length)
    {
        var kids = Children.Count;
        if (kids < 2) return Enumerable.Range(0, kids).Select(i => new BarRowMath.Slot(0, _desired.ElementAtOrDefault(i))).ToArray();
        var spaces = _desired.Skip(1).Take(kids - 2).ToList();
        var fill = Enumerable.Range(0, spaces.Count).Select(i => i < _fill.Length && _fill[i]).ToList();
        return BarRowMath.Layout(length, _desired[0], _desired[kids - 1], spaces, fill, _position);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var kids = Children.ToList();
        var cross = Cross(availableSize);
        foreach (var c in kids) c.Measure(Make(double.PositiveInfinity, cross));
        _desired = kids.Select(c => Main(c.DesiredSize)).ToList();
        var total = _desired.Sum();
        var avail = Main(availableSize);
        var length = _stretch && double.IsFinite(avail) ? avail : double.IsFinite(avail) ? Math.Min(avail, total) : total;
        _slots = Compute(length);
        for (var i = 0; i < kids.Count; i++) kids[i].Measure(Make(_slots[i].Size, cross));
        var crossDesired = kids.Count == 0 ? 0 : kids.Max(c => Cross(c.DesiredSize));
        return Make(length, double.IsFinite(cross) ? Math.Min(cross, crossDesired) : crossDesired);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var kids = Children.ToList();
        if (_desired.Count != kids.Count) _desired = kids.Select(c => Main(c.DesiredSize)).ToList();
        _slots = Compute(Main(finalSize));
        for (var i = 0; i < kids.Count; i++)
        {
            if (Math.Abs(Main(kids[i].DesiredSize) - _slots[i].Size) > 0.5) kids[i].Measure(Make(_slots[i].Size, Cross(finalSize)));
            kids[i].Arrange(_vertical ? new Rect(0, _slots[i].Start, finalSize.Width, _slots[i].Size) : new Rect(_slots[i].Start, 0, _slots[i].Size, finalSize.Height));
        }
        return finalSize;
    }
}

/// <summary>
/// One space on the bar: its tools in a scroller. When the tools don't fit, small arrows appear at the two ends of the
/// space and a 2 px line along it shows where you are (2.8; replaces the 2.7 scroll bar that covered the date on hover).
/// The mouse wheel scrolls it too (sideways on a horizontal bar).
/// </summary>
public sealed class SpaceScroller : Grid
{
    readonly ScrollViewer _sv;
    readonly Button _prev, _next;
    readonly Border _thumb;
    readonly Border _track;
    readonly bool _vertical;

    public ScrollViewer Viewer => _sv;
    public bool Overflows => _vertical ? _sv.Extent.Height > _sv.Viewport.Height + 1.5 : _sv.Extent.Width > _sv.Viewport.Width + 1.5;
    double _lastExtent = -1;
    /// <summary>How many times this space asked the bar for more room (for tests).</summary>
    public int Relayouts { get; private set; }
    public Button PreviousButton => _prev;
    public Button NextButton => _next;
    public Border Indicator => _thumb;
    /// <summary>The space this shows (for dragging tools on the bar).</summary>
    public Ledge.Core.BarSpaceDef? Space { get; init; }
    public Panel? Strip => _sv.Content as Panel;


    public SpaceScroller(Control content, bool vertical, SectionPosition align, string name)
    {
        _vertical = vertical;
        Avalonia.Automation.AutomationProperties.SetName(this, name);
        if (vertical)
        {
            content.VerticalAlignment = align switch { SectionPosition.Center => VerticalAlignment.Center, SectionPosition.Right => VerticalAlignment.Bottom, _ => VerticalAlignment.Top };
            RowDefinitions = new RowDefinitions("Auto,*,Auto");
        }
        else
        {
            content.HorizontalAlignment = align switch { SectionPosition.Center => HorizontalAlignment.Center, SectionPosition.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Left };
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
        }
        _sv = new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = vertical ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        Button Arrow(bool forward)
        {
            var icon = vertical ? (forward ? MaterialIconKind.ChevronDown : MaterialIconKind.ChevronUp) : (forward ? MaterialIconKind.ChevronRight : MaterialIconKind.ChevronLeft);
            var b = new Button
            {
                Classes = { "bar" }, Content = U.Icon(icon, 13), Padding = new Thickness(1), MinWidth = 0, MinHeight = 0,
                Width = vertical ? double.NaN : 16, Height = vertical ? 16 : double.NaN, IsVisible = false, Opacity = 0.75,
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            };
            var label = (forward ? "Scroll " + name + " forward" : "Scroll " + name + " back");
            ToolTip.SetTip(b, forward ? "More tools" : "Back");
            Avalonia.Automation.AutomationProperties.SetName(b, label);
            b.Click += (_, _) => ScrollBy(forward ? 1 : -1);
            // at the end the arrow just fades: no grey "disabled" box
            b.Styles.Add(new Avalonia.Styling.Style(x => x.OfType<Button>().Class(":disabled").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
            {
                Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Brushes.Transparent), new Avalonia.Styling.Setter(Visual.OpacityProperty, 0.35) },
            });
            return b;
        }
        _prev = Arrow(false); _next = Arrow(true);
        _track = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)), CornerRadius = new CornerRadius(1), IsHitTestVisible = false, IsVisible = false,
            Height = vertical ? double.NaN : 2, Width = vertical ? 2 : double.NaN,
            VerticalAlignment = vertical ? VerticalAlignment.Stretch : VerticalAlignment.Bottom, HorizontalAlignment = vertical ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
        };
        _thumb = new Border
        {
            Background = new SolidColorBrush(Win11.Accent), CornerRadius = new CornerRadius(1), IsHitTestVisible = false,
            Height = vertical ? double.NaN : 2, Width = vertical ? 2 : double.NaN,
            HorizontalAlignment = vertical ? HorizontalAlignment.Stretch : HorizontalAlignment.Left, VerticalAlignment = vertical ? VerticalAlignment.Top : VerticalAlignment.Stretch,
        };
        _track.Child = _thumb;
        Children.Add(_prev); Children.Add(_sv); Children.Add(_next); Children.Add(_track);
        if (vertical) { SetRow(_prev, 0); SetRow(_sv, 1); SetRow(_next, 2); SetRow(_track, 1); }
        else { SetColumn(_prev, 0); SetColumn(_sv, 1); SetColumn(_next, 2); SetColumn(_track, 1); }
        _sv.ScrollChanged += (_, _) => Update();
        _sv.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ExtentProperty)
            {
                // the tools inside grew or shrank (e.g. the clock with seconds): the bar must give this space a new size,
                // otherwise a Hug space keeps its old size and starts scrolling
                var ext = _vertical ? _sv.Extent.Height : _sv.Extent.Width;
                if (Math.Abs(ext - _lastExtent) > 0.5)
                {
                    var grew = ext > _lastExtent; _lastExtent = ext;
                    // only when the space now needs more room than it got (shrinking never makes it scroll)
                    var view = _vertical ? _sv.Viewport.Height : _sv.Viewport.Width;
                    if (grew && ext > view + 0.5) { Relayouts++; InvalidateMeasure(); (Parent as Layoutable)?.InvalidateMeasure(); }
                }
            }
            if (e.Property == ScrollViewer.ExtentProperty || e.Property == ScrollViewer.ViewportProperty || e.Property == ScrollViewer.OffsetProperty) Update();
        };
        if (!vertical)
            _sv.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) =>
            {
                if (!Overflows) return;
                var d = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
                _sv.Offset = new Vector(Math.Clamp(_sv.Offset.X - d * 48, 0, _sv.Extent.Width - _sv.Viewport.Width), 0);
                e.Handled = true;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>Scrolls most of a viewport forward (1) or back (-1).</summary>
    public void ScrollBy(int dir)
    {
        if (_vertical) _sv.Offset = new Vector(0, Math.Clamp(_sv.Offset.Y + dir * _sv.Viewport.Height * 0.8, 0, Math.Max(0, _sv.Extent.Height - _sv.Viewport.Height)));
        else _sv.Offset = new Vector(Math.Clamp(_sv.Offset.X + dir * _sv.Viewport.Width * 0.8, 0, Math.Max(0, _sv.Extent.Width - _sv.Viewport.Width)), 0);
    }

    void Update()
    {
        var over = Overflows;
        _prev.IsVisible = _next.IsVisible = _track.IsVisible = over;
        if (!over) return;
        var ext = _vertical ? _sv.Extent.Height : _sv.Extent.Width;
        var view = _vertical ? _sv.Viewport.Height : _sv.Viewport.Width;
        var off = _vertical ? _sv.Offset.Y : _sv.Offset.X;
        var track = view;
        var len = Math.Max(12, track * view / ext);
        var pos = (track - len) * (off / Math.Max(1, ext - view));
        _prev.IsEnabled = off > 0.5; _next.IsEnabled = off < ext - view - 0.5;
        if (_vertical) { _thumb.Height = len; _thumb.Margin = new Thickness(0, pos, 0, 0); }
        else { _thumb.Width = len; _thumb.Margin = new Thickness(pos, 0, 0, 0); }
    }
}
