using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Ledge.App.Ui;

/// <summary>
/// A tool's panel (2.9.0_UI1). Until 2.9.0 panels were light-dismiss popups, so anything that took the focus (a file
/// picker, a dialog, another window) closed them: the Image tool lost its panel on Browse and showed the picture only after
/// reopening. Now a panel is its own small window that stays open until its ✕, its tool's button on the bar or Esc closes
/// it (or a click outside, when Settings › Appearance › "Close panels when clicking outside" is on). It opens next to its
/// button, keeps that edge in place while its content grows, and fades and slides in.
/// </summary>
public sealed class ToolPanel : Window
{
    /// <summary>The tool whose panel this is ("" for All tools).</summary>
    public string ToolId { get; }
    public Control Body { get; }
    Control _anchor;
    readonly PlacementMode _placement;
    readonly Border _card;
    bool _dismissed;
    /// <summary>Shadow room around the card, in DIPs.</summary>
    const double Room = 16;

    /// <summary>The panel was closed (raised at once, before the closing animation).</summary>
    public event Action? Dismissed;
    public bool IsOpen => !_dismissed;

    public ToolPanel(Control body, Control anchor, PlacementMode placement, string toolId)
    {
        ToolId = toolId;
        Body = body;
        _anchor = anchor;
        _placement = placement;
        Title = "Ledge panel";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None };
        ShowActivated = true;
        _card = new Border
        {
            Child = body,
            Padding = new Thickness(14, 12, 8, 12),
            Margin = new Thickness(Room),
            BorderThickness = new Thickness(1),
        };
        _card[!Border.BackgroundProperty] = new DynamicResourceExtension("LedgeSurface");
        _card[!Border.BorderBrushProperty] = new DynamicResourceExtension("LedgeStroke");
        _card[!Border.CornerRadiusProperty] = new DynamicResourceExtension("LedgeRadiusLarge");
        _card[!Border.BoxShadowProperty] = new DynamicResourceExtension("LedgeShadow");
        Content = _card;
        var dy = placement == PlacementMode.Bottom ? -10 : placement == PlacementMode.Top ? 10 : 0;
        var dx = placement == PlacementMode.Right ? -10 : placement == PlacementMode.Left ? 10 : 0;
        Motion.In(_card, dx, dy);

        KeyDown += (_, e) => { if (e.Key == Key.Escape && !e.Handled) { e.Handled = true; Hide(); } };
        // keyboard (2.9.0_UI1): Tab and Shift+Tab go round inside the panel instead of leaving it
        KeyboardNavigation.SetTabNavigation(_card, KeyboardNavigationMode.Cycle);
        Opened += (_, _) =>
        {
            try { AppHost.Platform.HideFromTaskSwitcher(this); } catch { }
            Place();
            Dispatcher.UIThread.Post(Place, DispatcherPriority.Background);
        };
        // content grew or shrank: keep the edge next to the bar where it is
        PropertyChanged += (_, e) => { if (e.Property == ClientSizeProperty && IsVisible) Place(); };
        Deactivated += (_, _) => OnDeactivated();
    }

    /// <summary>Moves the panel next to another button (the bar was rebuilt while it was open).</summary>
    public void Reanchor(Control anchor) { _anchor = anchor; Place(); }

    void OnDeactivated()
    {
        if (_dismissed || !AppHost.Settings.PanelsCloseOnOutsideClick) return;
        // a file picker or dialog opened from the panel takes the focus: keep the panel
        DispatcherTimer.RunOnce(() =>
        {
            if (_dismissed || IsActive || BarWindow.HeldPopups > 0) return;
            if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d
                && d.Windows.Any(w => w != this && w.IsActive && w is not BarWindow)) return;   // focus moved to another Ledge window
            Hide();
        }, TimeSpan.FromMilliseconds(180));
    }

    /// <summary>Closes the panel (fades out). Safe to call more than once.</summary>
    public new void Hide()
    {
        if (_dismissed) return;
        _dismissed = true;
        try { Dismissed?.Invoke(); } catch (Exception ex) { Log.Error("panel dismissed", ex); }
        if (!IsVisible) { Close(); return; }
        IsHitTestVisible = false;
        Motion.Out(_card, () => { try { Close(); } catch { } },
            _placement == PlacementMode.Left ? 8 : _placement == PlacementMode.Right ? -8 : 0,
            _placement == PlacementMode.Top ? 8 : _placement == PlacementMode.Bottom ? -8 : 0);
    }

    /// <summary>Puts the panel next to its anchor, inside the work area, away from a reserved Maximum view.</summary>
    public void Place()
    {
        if (_dismissed) return;
        try
        {
            var anchorTl = TopLevel.GetTopLevel(_anchor);
            if (anchorTl == null || !_anchor.IsAttachedToVisualTree()) return;
            var a0 = _anchor.PointToScreen(new Point(0, 0));
            var asc = anchorTl.RenderScaling;
            var aRect = new PixelRect(a0.X, a0.Y, (int)Math.Round(_anchor.Bounds.Width * asc), (int)Math.Round(_anchor.Bounds.Height * asc));
            var screen = Screens.ScreenFromPoint(aRect.Center) ?? Screens.Primary;
            if (screen == null) return;
            var sc = screen.Scaling;
            var wa = screen.WorkingArea;
            // a docked bar reserves its edge, so its own rectangle may sit outside the work area: use the full screen there
            var area = wa.Contains(aRect.Center) ? wa : screen.Bounds;
            var w = (int)Math.Round(ClientSize.Width * sc);
            var h = (int)Math.Round(ClientSize.Height * sc);
            if (w <= 0 || h <= 0) return;
            var room = (int)Math.Round(Room * sc);
            var gap = (int)Math.Round(6 * sc);
            var placement = _placement;
            int x, y;
            int Above() => aRect.Y - gap - (h - room);
            int Below() => aRect.Bottom + gap - room;
            switch (placement)
            {
                case PlacementMode.Bottom:
                    x = aRect.Center.X - w / 2; y = Below();
                    if (y + h - room > area.Bottom && Above() + room >= area.Y) y = Above();
                    break;
                case PlacementMode.Left:
                    x = aRect.X - gap - (w - room); y = aRect.Center.Y - h / 2; break;
                case PlacementMode.Right:
                    x = aRect.Right + gap - room; y = aRect.Center.Y - h / 2; break;
                default:
                    x = aRect.Center.X - w / 2; y = Above();
                    if (y + room < area.Y) y = Below();
                    break;
            }
            // keep the card (not its shadow room) inside the screen
            var edge = (int)Math.Round(8 * sc);
            x = Math.Clamp(x, area.X - room + edge, Math.Max(area.X - room + edge, area.Right - w + room - edge));
            y = Math.Clamp(y, area.Y - room + edge, Math.Max(area.Y - room + edge, area.Bottom - h + room - edge));
            // "Reserve Screen Window": never over the Maximum view's strip
            if (AppHost.Settings.ExpandedReserve && SidePanelWindow.ReservedRect is { } r && x + w - room > r.X && x + room < r.Right)
                x = AppHost.Settings.ExpandedSide != "Left" ? r.X - gap - (w - room) : r.Right + gap - room;
            Position = new PixelPoint(x, y);
        }
        catch (Exception ex) { Log.Error("panel place", ex); }
    }

    /// <summary>The card's rectangle on screen in physical pixels.</summary>
    public PixelRect? CardRect => BarWindow.ScreenRectOf(_card);
}
