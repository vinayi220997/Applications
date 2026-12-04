using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>
/// Floating island: Bar position "Floating" turns the bar into a movable island. It can be dragged anywhere (kept on screen),
/// laid out horizontally or vertically, snapped to an edge or corner, made transparent (Hide) or collapsed to a circle
/// (Minimize). Hide and Minimize are independent. The geometry and timers live in Ledge.Core (IslandGeometry, IslandVisibility).
/// </summary>
public sealed partial class BarWindow
{
    public IslandVisibility IslandState { get; } = new();
    Control? _islandLayout;
    DispatcherTimer? _islandTimer, _moveTimer;
    PixelPoint _dragStartWindow;
    PixelPoint _dragStartPointer;
    bool _pressed, _dragging, _pointerInside, _placePending;
    DateTime _lastInteraction = DateTime.Now;
    const double CircleSize = 44;

    /// <summary>The island (or circle) rectangle in physical pixels, for tests.</summary>
    // Our own copy of the island's place: on some systems (X11) Position reads back late after it is set.
    PixelPoint _islandPos;
    public PixelRect IslandRect => new(Island ? _islandPos : Position, PixelSize.FromSize(ClientSize, Scaling));

    void SetIslandPos(PixelPoint p)
    {
        _islandPos = p;
        Position = p;
        DockedRect = new PixelRect(p, PixelSize.FromSize(ClientSize, Scaling));
    }
    public bool IsDraggingIsland => _dragging;
    public double IslandOpacity => _root.Opacity;
    public bool ShowsCircle => _root.Child is Border b && b.CornerRadius.TopLeft >= CircleSize / 2 - 1;
    double Scaling => (Screens.ScreenFromWindow(this) ?? Screens.Primary)?.Scaling ?? 1;

    void InitIsland()
    {
        var s = AppHost.Settings;
        IslandState.SetHidden(s.IslandHidden);
        IslandState.SetMinimized(s.IslandMinimized);
        ApplyIslandTimings();
        IslandState.Changed += OnIslandStateChanged;
        AppHost.SettingsChanged += ApplyIslandTimings;

        // a click on a faded island only reveals it; it doesn't press the tool underneath
        _root.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (Island && !IslandState.Minimized && IslandState.Click()) e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _root.AddHandler(PointerPressedEvent, OnIslandPressed, Avalonia.Interactivity.RoutingStrategies.Bubble);
        _root.AddHandler(PointerMovedEvent, OnIslandMoved, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _root.AddHandler(PointerReleasedEvent, OnIslandReleased, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        PointerEntered += (_, _) => { _pointerInside = true; _lastInteraction = DateTime.Now; IslandState.PointerEntered(); };
        PointerExited += (_, _) => { _pointerInside = false; _lastInteraction = DateTime.Now; IslandState.PointerExited(); };

        if (Motion.Enabled)
            _root.Transitions = new Avalonia.Animation.Transitions
            {
                new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(600), Easing = new Avalonia.Animation.Easings.CubicEaseInOut() },
            };
        _islandTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => IslandTick());
        _islandTimer.Start();
        ApplyIslandOpacity();
    }

    void ApplyIslandTimings()
    {
        var s = AppHost.Settings;
        IslandState.AutoTransparency = s.IslandAutoTransparency;
        IslandState.RevealAfter = TimeSpan.FromSeconds(s.IslandRevealSeconds);
        IslandState.FadeAfter = TimeSpan.FromSeconds(s.IslandFadeSeconds);
        // settings page switches feed the state machine (each one independently)
        if (IslandState.Hidden != s.IslandHidden) IslandState.SetHidden(s.IslandHidden);
        if (IslandState.Minimized != s.IslandMinimized)
        {
            IslandState.SetMinimized(s.IslandMinimized);
            if (Island) { _root.Child = s.IslandMinimized ? IslandCircle() : _islandLayout; DockIsland(); }
        }
        ApplyIslandOpacity();
    }

    void IslandTick()
    {
        if (!Island || !IsVisible) return;
        IslandState.Tick();
        var s = AppHost.Settings;
        if (s.IslandAutoMinimize && !IslandState.Minimized && !_pointerInside && OpenFlyout == null && !_dragging
            && DateTime.Now - _lastInteraction > TimeSpan.FromMinutes(s.IslandAutoMinimizeMinutes))
            SetIslandMinimized(true);
    }

    void OnIslandStateChanged()
    {
        var s = AppHost.Settings;
        if (s.IslandHidden != IslandState.Hidden) { s.IslandHidden = IslandState.Hidden; s.Save(); }
        ApplyIslandOpacity();
    }

    void ApplyIslandOpacity()
    {
        if (!Island) { _root.Opacity = 1; return; }
        var s = AppHost.Settings;
        _root.Opacity = IslandState.Minimized ? s.IslandIconOpacity / 100.0 : IslandState.IsFaded ? Math.Max(0.02, s.IslandHiddenOpacity / 100.0) : 1;
        ToolTip.SetTip(_root, IslandState.IsFaded ? $"Ledge (hidden). Rest the pointer here for {s.IslandRevealSeconds} s or click to show it." : null);
    }

    /// <summary>Hide: fade the island in place (same size, shape and position). Independent of Minimize.</summary>
    public void SetIslandHidden(bool on)
    {
        AppHost.Settings.IslandHidden = on;
        AppHost.Settings.Save();
        IslandState.SetHidden(on);
        if (on) Toast.Show($"Ledge is hidden. Rest the pointer on it for {AppHost.Settings.IslandRevealSeconds} s, or click it, to see it.", seconds: 4);
    }

    /// <summary>Minimize: swap the island for a small circle (and back). Independent of Hide.</summary>
    public void SetIslandMinimized(bool on)
    {
        if (!Island || IslandState.Minimized == on) return;
        var s = AppHost.Settings;
        if (on) SaveIslandPlace(); else SaveIconPlace();
        OpenFlyout?.Hide();
        void Swap()
        {
            s.IslandMinimized = on;
            s.Save();
            IslandState.SetMinimized(on);
            _root.Child = on ? IslandCircle() : _islandLayout;
            _root.Padding = new Thickness(0);
            DockIsland();
            if (Motion.Enabled && _root.Child is Control c) Motion.In(c, 0, 0);
            ApplyIslandOpacity();
        }
        if (Motion.Enabled && IsVisible) { _root.Opacity = 0; DispatcherTimer.RunOnce(Swap, TimeSpan.FromMilliseconds(180)); }
        else Swap();
    }

    public void SetIslandOrientation(IslandOrientation o)
    {
        if (AppHost.Settings.IslandOrientation == o) return;
        SaveIslandPlace();
        AppHost.Settings.IslandOrientation = o;
        AppHost.SaveSettings(); // rebuilds the layout, then DockIsland keeps the centre
    }

    public void SetIslandSnap(IslandSnap mode)
    {
        AppHost.Settings.IslandSnap = mode;
        AppHost.Settings.Save();
        SettleIsland(animate: true);
    }

    Control IslandCircle()
    {
        Control logo;
        try { logo = new Image { Source = new Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Ledge/Assets/ledge-64.png"))), Width = 24, Height = 24 }; }
        catch { logo = U.Icon(MaterialIconKind.DockWindow, 22); }
        var circle = new Border
        {
            Width = CircleSize, Height = CircleSize, CornerRadius = new CornerRadius(CircleSize / 2),
            Background = _root.Background, BorderBrush = _root.BorderBrush, BorderThickness = new Thickness(1),
            Child = logo, Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        logo.HorizontalAlignment = HorizontalAlignment.Center; logo.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(circle, "Ledge (minimized). Click to restore, drag to move.");
        Avalonia.Automation.AutomationProperties.SetName(circle, "Restore Ledge");
        return circle;
    }

    /// <summary>Grip at the start of the island and small Hide / Minimize buttons at the end.</summary>
    void AddIslandControls(Orientation orientation)
    {
        var grip = new Border
        {
            Child = U.Icon(Vertical ? MaterialIconKind.DragHorizontal : MaterialIconKind.DragVertical, 16),
            Background = Brushes.Transparent, Padding = new Thickness(4), Opacity = 0.6,
            Cursor = new Cursor(StandardCursorType.SizeAll), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        ToolTip.SetTip(grip, "Drag to move the island");
        _main.Children.Insert(0, grip);
        Button Small(MaterialIconKind icon, string tip, Action a)
        {
            var b = new Button { Classes = { "bar" }, Content = U.Icon(icon, Math.Max(13, IconSize - 3)), Padding = ItemPadding, Opacity = 0.7 };
            ToolTip.SetTip(b, tip);
            Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => U.Safe(a);
            return b;
        }
        _end.Children.Add(Small(MaterialIconKind.EyeOffOutline, "Hide (make the island transparent)", () => SetIslandHidden(true)));
        _end.Children.Add(Small(MaterialIconKind.WindowMinimize, "Minimize to a small circle", () => SetIslandMinimized(true)));
    }

    MenuItem IslandMenu()
    {
        MenuItem Item(string header, Action a, bool check = false) { var m = new MenuItem { Header = (check ? "✓ " : "    ") + header }; m.Click += (_, _) => U.Safe(a); return m; }
        var m = new MenuItem { Header = "Floating island", IsVisible = Island };
        if (!Island) return m;
        var s = AppHost.Settings;
        m.Items.Add(Item("Hide (transparent)", () => SetIslandHidden(!IslandState.Hidden), IslandState.Hidden));
        m.Items.Add(Item("Minimize to circle", () => SetIslandMinimized(true)));
        m.Items.Add(new Separator());
        m.Items.Add(Item("Horizontal", () => SetIslandOrientation(IslandOrientation.Horizontal), s.IslandOrientation == IslandOrientation.Horizontal));
        m.Items.Add(Item("Vertical", () => SetIslandOrientation(IslandOrientation.Vertical), s.IslandOrientation == IslandOrientation.Vertical));
        m.Items.Add(new Separator());
        m.Items.Add(Item("Free position", () => SetIslandSnap(IslandSnap.Free), s.IslandSnap == IslandSnap.Free));
        m.Items.Add(Item("Snap to edge", () => SetIslandSnap(IslandSnap.Edge), s.IslandSnap == IslandSnap.Edge));
        m.Items.Add(Item("Snap to corner", () => SetIslandSnap(IslandSnap.Corner), s.IslandSnap == IslandSnap.Corner));
        m.Items.Add(new Separator());
        m.Items.Add(Item("Floating settings…", () => SettingsWindow.ShowPage("personalization")));
        return m;
    }

    // ------------------------------------------------------------------ placement

    Screen? IslandScreen()
    {
        var all = Screens.All;
        if (all.Count == 0) return null;
        return AppHost.Settings.MonitorIndex < all.Count ? all[AppHost.Settings.MonitorIndex] : Screens.Primary ?? all[0];
    }

    static Box ToBox(PixelRect r) => new(r.X, r.Y, r.Width, r.Height);

    /// <summary>Sizes the window to the island (or circle) and puts it at its saved place. No screen space is reserved.</summary>
    void DockIsland()
    {
        AppHost.Platform.UndockBar(this); // floating never reserves screen space
        var screen = IslandScreen();
        if (screen == null) return;
        var wa = screen.WorkingArea;
        var sc = screen.Scaling;
        var thick = AppHost.Settings.Thickness + 8; // bar size + the island's margin
        if (IslandState.Minimized)
        {
            SizeToContent = SizeToContent.Manual;
            MaxWidth = MaxHeight = double.PositiveInfinity;
            Width = Height = CircleSize + 8;
        }
        else if (Vertical)
        {
            Width = thick; MaxWidth = double.PositiveInfinity;
            MaxHeight = wa.Height / sc * 0.9;
            SizeToContent = SizeToContent.Height;
        }
        else
        {
            Height = thick; MaxHeight = double.PositiveInfinity;
            MaxWidth = wa.Width / sc * 0.9;
            SizeToContent = SizeToContent.Width;
        }
        _placePending = true;
        Dispatcher.UIThread.Post(() => { _placePending = false; PlaceIsland(fromSaved: true); }, DispatcherPriority.Background);
    }

    /// <summary>Puts the island at its saved fraction (or keeps its current place after a resize), snapped per the setting.</summary>
    void PlaceIsland(bool fromSaved)
    {
        if (!Island || _dragging || (!fromSaved && _placePending)) return;
        var screen = IslandScreen();
        if (screen == null) return;
        var work = ToBox(screen.WorkingArea);
        var size = PixelSize.FromSize(ClientSize, screen.Scaling);
        if (size.Width <= 0 || size.Height <= 0) return;
        var s = AppHost.Settings;
        Box target;
        if (IslandState.Minimized)
        {
            var (fx, fy) = s.IslandIconX >= 0 && s.IslandIconY >= 0 ? (s.IslandIconX, s.IslandIconY) : (s.IslandX, s.IslandY);
            target = IslandGeometry.Snap(IslandGeometry.FromFraction(fx, fy, size.Width, size.Height, work), work, s.IslandSnap);
        }
        else if (fromSaved)
            target = IslandGeometry.Snap(IslandGeometry.FromFraction(s.IslandX, s.IslandY, size.Width, size.Height, work), work, s.IslandSnap);
        else
            target = IslandGeometry.Resize(new Box(DockedRect.X, DockedRect.Y, DockedRect.Width, DockedRect.Height), size.Width, size.Height, work, s.IslandSnap);
        SetIslandPos(new PixelPoint((int)Math.Round(target.X), (int)Math.Round(target.Y)));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // tools coming and going change the island's size: keep it on screen and against its edge/corner
        if (change.Property == ClientSizeProperty && Island && IsVisible && !_dragging && DockedRect.Width > 0)
            Dispatcher.UIThread.Post(() => PlaceIsland(fromSaved: false), DispatcherPriority.Background);
    }

    void SaveIslandPlace()
    {
        if (!Island || IslandState.Minimized || IslandScreen() is not { } sc) return;
        var (fx, fy) = IslandGeometry.ToFraction(ToBox(IslandRect), ToBox(sc.WorkingArea));
        AppHost.Settings.IslandX = fx; AppHost.Settings.IslandY = fy;
        AppHost.Settings.Save();
    }

    void SaveIconPlace()
    {
        if (!Island || !IslandState.Minimized || IslandScreen() is not { } sc) return;
        var (fx, fy) = IslandGeometry.ToFraction(ToBox(IslandRect), ToBox(sc.WorkingArea));
        AppHost.Settings.IslandIconX = fx; AppHost.Settings.IslandIconY = fy;
        AppHost.Settings.Save();
    }

    /// <summary>Moves the island (or circle) to a point, kept on screen. Used by dragging and by tests.</summary>
    public void MoveIslandTo(PixelPoint p)
    {
        var screen = Screens.ScreenFromPoint(p + new PixelPoint((int)(IslandRect.Width / 2), (int)(IslandRect.Height / 2))) ?? IslandScreen();
        if (screen == null) return;
        var r = IslandGeometry.Clamp(new Box(p.X, p.Y, IslandRect.Width, IslandRect.Height), ToBox(screen.WorkingArea));
        SetIslandPos(new PixelPoint((int)Math.Round(r.X), (int)Math.Round(r.Y)));
    }

    /// <summary>After a drag: snap per the setting (animated), remember the screen and the place.</summary>
    public void SettleIsland(bool animate)
    {
        if (!Island) return;
        var all = Screens.All;
        var centre = IslandRect.Center;
        var screen = Screens.ScreenFromPoint(centre) ?? IslandScreen();
        if (screen == null) return;
        var idx = all.ToList().IndexOf(screen);
        if (idx >= 0 && idx != AppHost.Settings.MonitorIndex) AppHost.Settings.MonitorIndex = idx;
        var target = IslandGeometry.Snap(ToBox(IslandRect), ToBox(screen.WorkingArea), AppHost.Settings.IslandSnap);
        void Done()
        {
            if (IslandState.Minimized) SaveIconPlace(); else SaveIslandPlace();
        }
        AnimateTo(new PixelPoint((int)Math.Round(target.X), (int)Math.Round(target.Y)), animate, Done);
    }

    void AnimateTo(PixelPoint to, bool animate, Action done)
    {
        _moveTimer?.Stop();
        var from = _islandPos;
        if (!animate || !Motion.Enabled || from == to) { SetIslandPos(to); done(); return; }
        var start = DateTime.Now;
        const double ms = 200;
        _moveTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) =>
        {
            var t = (DateTime.Now - start).TotalMilliseconds / ms;
            var (x, y) = IslandGeometry.Ease(from.X, from.Y, to.X, to.Y, t);
            SetIslandPos(new PixelPoint((int)Math.Round(x), (int)Math.Round(y)));
            if (t >= 1) { _moveTimer!.Stop(); SetIslandPos(to); done(); }
        });
        _moveTimer.Start();
    }

    // ------------------------------------------------------------------ dragging

    PixelPoint ScreenPoint(PointerEventArgs e) => this.PointToScreen(e.GetPosition(this));

    void OnIslandPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!Island || e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _pressed = true;
        _dragging = false;
        _dragStartPointer = ScreenPoint(e);
        _dragStartWindow = _islandPos;
        _lastInteraction = DateTime.Now;
        e.Pointer.Capture(_root);
    }

    void OnIslandMoved(object? sender, PointerEventArgs e)
    {
        if (!_pressed || !Island) return;
        var p = ScreenPoint(e);
        var dx = p.X - _dragStartPointer.X; var dy = p.Y - _dragStartPointer.Y;
        if (!_dragging && !IslandGeometry.IsDrag(dx, dy)) return;
        if (!_dragging) { _dragging = true; OpenFlyout?.Hide(); _moveTimer?.Stop(); }
        MoveIslandTo(new PixelPoint(_dragStartWindow.X + dx, _dragStartWindow.Y + dy));
    }

    void OnIslandReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pressed) return;
        _pressed = false;
        e.Pointer.Capture(null);
        _lastInteraction = DateTime.Now;
        if (_dragging) { _dragging = false; SettleIsland(animate: true); return; }
        if (IslandState.Minimized) SetIslandMinimized(false); // a click (not a drag) on the circle restores the island
    }

    PlacementMode IslandPlacement()
    {
        var sc = IslandScreen();
        if (sc == null) return PlacementMode.Top;
        var wa = sc.WorkingArea;
        var cx = IslandRect.Center.X; var cy = IslandRect.Center.Y;
        return Vertical ? (cx < wa.X + wa.Width / 2.0 ? PlacementMode.Right : PlacementMode.Left)
                        : (cy < wa.Y + wa.Height / 2.0 ? PlacementMode.Bottom : PlacementMode.Top);
    }

    /// <summary>Where popups open from the bar or island (shared with the launcher groups).</summary>
    public static PlacementMode PopupPlacement => App.Bar?.Placement ?? PlacementMode.Top;
}
