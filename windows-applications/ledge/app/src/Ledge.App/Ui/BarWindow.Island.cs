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
/// laid out horizontally or vertically, snapped to an edge or corner, made transparent (Hide) or collapsed to a square
/// (Minimize, a small square with a 2×2 grid icon). Hide and Minimize are independent settings. The geometry and timers live in Ledge.Core (IslandGeometry, IslandVisibility).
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
    const double SquareSize = 44;
    Button? _hideButton;
    Control? _squareGrid, _squareMax;

    /// <summary>The island (or square) rectangle in physical pixels, for tests.</summary>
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
    /// <summary>True when the minimized square (not the full island) is showing.</summary>
    public bool ShowsSquare => _root.Child is Border { Name: "IslandSquare" };
    /// <summary>True when the minimized square currently shows its Maximize button.</summary>
    public bool ShowsMaximize => _squareMax is { } m && ShowsSquare && m.Opacity > 0.5;
    /// <summary>The Hide/Unhide button's current label, for tests.</summary>
    public Button? IslandHideButton => _hideButton;
    bool? _testPointer;
    /// <summary>Self-test only: pretend the pointer is over the island (true), away (false), or use the real pointer (null).</summary>
    public void SimulatePointer(bool? inside)
    {
        _testPointer = inside;
        if (inside is { } v) { _pointerInside = v; IslandState.SetPointerInside(v); }
    }
    public string? HideButtonLabel => _hideButton is { } b ? Avalonia.Automation.AutomationProperties.GetName(b) : null;
    double Scaling => (Screens.ScreenFromWindow(this) ?? Screens.Primary)?.Scaling ?? 1;

    void InitIsland()
    {
        var s = AppHost.Settings;
        IslandState.SetHidden(s.IslandHidden);
        IslandState.SetMinimized(s.IslandMinimized);
        ApplyIslandTimings();
        IslandState.Changed += OnIslandStateChanged;
        AppHost.SettingsChanged += ApplyIslandTimings;

        // a click on a faint island shows it at once; the click still reaches the button under the pointer
        // (a faint island stays fully interactive; nothing is swallowed or blocked)
        _root.AddHandler(PointerPressedEvent, (_, _) =>
        {
            if (Island && !IslandState.Minimized) IslandState.Click();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        _root.AddHandler(PointerPressedEvent, OnIslandPressed, Avalonia.Interactivity.RoutingStrategies.Bubble);
        _root.AddHandler(PointerMovedEvent, OnIslandMoved, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _root.AddHandler(PointerReleasedEvent, OnIslandReleased, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        // pointer events give a quick first answer; on Windows the tick also checks the real cursor position, because
        // enter/leave events can be missed when the window changes size under the pointer (Hide, Minimize, Maximize)
        PointerEntered += (_, _) => { if (_testPointer != null) return; _pointerInside = true; _lastInteraction = DateTime.Now; IslandState.SetPointerInside(true); };
        PointerExited += (_, _) =>
        {
            _pointerInside = false; _lastInteraction = DateTime.Now;
            if (!_pressed && OpenFlyout == null && _testPointer == null) IslandState.SetPointerInside(false);
        };

        if (Motion.Enabled)
            _root.Transitions = new Avalonia.Animation.Transitions
            {
                new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(600), Easing = new Avalonia.Animation.Easings.CubicEaseInOut() },
            };
        _islandTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, (_, _) => IslandTick());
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
            if (Island) { _root.Child = s.IslandMinimized ? IslandSquare() : _islandLayout; DockIsland(); }
        }
        ApplyIslandOpacity();
    }

    void IslandTick()
    {
        if (!Island || !IsVisible) return;
        if (_testPointer is { } tp) IslandState.SetPointerInside(tp);
        else if (OperatingSystem.IsWindows() && !_dragging)
        {
            var c = AppHost.Platform.CursorPosition();
            var inside = IslandRect.Contains(c) || _pressed || OpenFlyout != null;
            if (inside != _pointerInside) { _pointerInside = inside; _lastInteraction = DateTime.Now; }
            IslandState.SetPointerInside(inside);
        }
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
        UpdateIslandButtons();
    }

    /// <summary>Keeps the Hide/Unhide button and the square's Maximize button in step with the state.</summary>
    void UpdateIslandButtons()
    {
        if (_hideButton != null)
        {
            var hidden = IslandState.Hidden;
            _hideButton.Content = U.Icon(hidden ? MaterialIconKind.EyeOutline : MaterialIconKind.EyeOffOutline, Math.Max(13, IconSize - 3));
            var tip = hidden ? "Unhide (show the island normally)" : "Hide (make the island transparent)";
            ToolTip.SetTip(_hideButton, tip);
            Avalonia.Automation.AutomationProperties.SetName(_hideButton, hidden ? "Unhide" : "Hide");
        }
        if (_squareMax != null && _squareGrid != null)
        {
            var max = IslandState.ShowMaximize && !_dragging;
            _squareMax.Opacity = max ? 1 : 0;
            _squareGrid.Opacity = max ? 0 : 1;
        }
    }

    void ApplyIslandOpacity()
    {
        if (!Island) { _root.Opacity = 1; return; }
        var s = AppHost.Settings;
        // the same rule expanded or minimized: faint only while Hide is on and not temporarily revealed
        _root.Opacity = IslandState.IsFaded ? Math.Max(0.05, s.IslandHiddenOpacity / 100.0) : 1;
        ToolTip.SetTip(_root, !IslandState.IsFaded ? null : s.IslandAutoTransparency
            ? $"Ledge (hidden). Rest the pointer here for {s.IslandRevealSeconds} s or click to show it. Right-click › Unhide to turn Hide off."
            : "Ledge (hidden). Right-click › Unhide, or use the eye button, to show it again.");
    }

    /// <summary>Hide / Unhide: changes only the opacity (same size, shape, position; still clickable). Independent of Minimize.</summary>
    public void SetIslandHidden(bool on)
    {
        if (AppHost.Settings.IslandHidden != on) { AppHost.Settings.IslandHidden = on; AppHost.Settings.Save(); }
        IslandState.SetHidden(on);
        if (on && Island) Toast.Show(AppHost.Settings.IslandAutoTransparency
            ? $"Ledge is hidden. Rest the pointer on it for {AppHost.Settings.IslandRevealSeconds} s to see it. The eye button or right-click › Unhide turns Hide off."
            : "Ledge is hidden. The eye button or right-click › Unhide turns Hide off.", seconds: 5);
    }

    bool _morphing;
    Size? _expandedSize; // the full island's last size (DIPs), so Maximize knows how big to grow
    public bool IsMorphing => _morphing;

    /// <summary>
    /// Minimize / Maximize: the island shrinks into the square right where it is, and the square grows back into the
    /// island right where the square is (centre kept; an island resting on an edge or corner stays there). One smooth
    /// size-and-position animation, no jump to an older saved place. Never changes Hide.
    /// </summary>
    public void SetIslandMinimized(bool on)
    {
        if (!Island || IslandState.Minimized == on || _morphing) return;
        var s = AppHost.Settings;
        OpenFlyout?.Hide();
        var screen = IslandScreen();
        if (screen == null || !IsVisible || ClientSize.Width <= 0)
        {
            s.IslandMinimized = on; s.Save();
            IslandState.SetMinimized(on);
            _root.Child = on ? IslandSquare() : _islandLayout;
            if (!on) _squareGrid = _squareMax = null;
            DockIsland();
            return;
        }
        var sc = screen.Scaling;
        var work = ToBox(screen.WorkingArea);
        var from = ToBox(IslandRect);
        if (on) _expandedSize = ClientSize;
        var target = on ? new Size(SquareSize + 8, SquareSize + 8) : ExpandedSize(screen);
        var to = IslandGeometry.Resize(from, target.Width * sc, target.Height * sc, work, s.IslandSnap);

        // the place each form ends up is where it is saved, so a restart shows it exactly there
        var (fx, fy) = IslandGeometry.ToFraction(to, work);
        if (on) { s.IslandIconX = fx; s.IslandIconY = fy; } else { s.IslandX = fx; s.IslandY = fy; }
        s.IslandMinimized = on;
        s.Save();
        IslandState.SetMinimized(on);

        _morphing = true;
        _moveTimer?.Stop();
        SizeToContent = SizeToContent.Manual;
        MaxWidth = MaxHeight = double.PositiveInfinity;
        if (on)
        {
            // the tools give way to the grid icon at once; the box then compresses around it
            _root.Child = IslandSquare();
            if (Motion.Enabled && _root.Child is Control sq) Motion.In(sq, 0, 0);
        }
        else if (_squareGrid != null) { _squareGrid.Opacity = 0; if (_squareMax != null) _squareMax.Opacity = 0; }
        ApplyIslandOpacity();

        void Finish()
        {
            if (!on)
            {
                _squareGrid = _squareMax = null;
                _root.Child = _islandLayout; // the tools appear once the box has grown
                if (Motion.Enabled && _islandLayout != null) Motion.In(_islandLayout, 0, 0);
            }
            _morphing = false;
            DockIsland(); // back to sizing by content, at the saved place (= where the animation ended)
            ApplyIslandOpacity();
            UpdateIslandButtons();
        }
        if (!Motion.Enabled) { SetMorphFrame(to, sc); Finish(); return; }
        var start = DateTime.Now;
        const double ms = 240;
        _moveTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) =>
        {
            if (!Island) { StopIslandMotion(); return; }
            var t = Math.Clamp((DateTime.Now - start).TotalMilliseconds / ms, 0, 1);
            var e = 1 - Math.Pow(1 - t, 3);
            SetMorphFrame(new Box(from.X + (to.X - from.X) * e, from.Y + (to.Y - from.Y) * e,
                from.W + (to.W - from.W) * e, from.H + (to.H - from.H) * e), sc);
            if (t >= 1) { _moveTimer!.Stop(); SetMorphFrame(to, sc); Finish(); }
        });
        _moveTimer.Start();
    }

    /// <summary>Stops island animations when the bar docks again (2.9.0_UI1 fix: the bar kept the island's 1200 px width).</summary>
    void StopIslandMotion()
    {
        _moveTimer?.Stop();
        _morphing = false; _placePending = false;
    }

    void SetMorphFrame(Box b, double sc)
    {
        if (!Island) return;
        Width = Math.Max(1, b.W / sc);
        Height = Math.Max(1, b.H / sc);
        _islandPos = new PixelPoint((int)Math.Round(b.X), (int)Math.Round(b.Y));
        Position = _islandPos;
        DockedRect = new PixelRect(_islandPos, new PixelSize((int)Math.Round(b.W), (int)Math.Round(b.H)));
    }

    /// <summary>The size the full island will have (DIPs): its last size, else a measured guess.</summary>
    Size ExpandedSize(Screen screen)
    {
        var thick = AppHost.Settings.Thickness + 8;
        var wa = screen.WorkingArea; var sc = screen.Scaling;
        var maxW = wa.Width / sc * IslandMaxWidth; var maxH = wa.Height / sc * 0.9;
        if (_expandedSize is { } last && (Vertical ? Math.Abs(last.Width - thick) < 1 : Math.Abs(last.Height - thick) < 1))
            return last;
        double len = 0;
        if (_islandLayout != null)
        {
            _islandLayout.Measure(Vertical ? new Size(thick, double.PositiveInfinity) : new Size(double.PositiveInfinity, thick));
            len = Vertical ? _islandLayout.DesiredSize.Height : _islandLayout.DesiredSize.Width;
        }
        if (len < 100) len = 480;
        return Vertical ? new Size(thick, Math.Min(len + 8, maxH)) : new Size(Math.Min(len + 8, maxW), thick);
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

    /// <summary>
    /// The minimized control: a small rounded square with a generic 2×2 grid icon (no logo). While the pointer is over a
    /// fully visible square, the icon gives way to a Maximize button; a click (not a drag) on it restores the island.
    /// </summary>
    Control IslandSquare()
    {
        var size = Math.Max(16, IconSize + 2);
        var grid = U.Icon(MaterialIconKind.ViewGrid, size);
        grid.HorizontalAlignment = HorizontalAlignment.Center; grid.VerticalAlignment = VerticalAlignment.Center;
        var max = new Border
        {
            CornerRadius = new CornerRadius(8), Margin = new Thickness(4),
            Background = new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)),
            Child = U.Icon(MaterialIconKind.WindowMaximize, size),
            Opacity = 0, IsHitTestVisible = false, // the square itself takes the click, so dragging still works anywhere
        };
        if (max.Child is Control mi) { mi.HorizontalAlignment = HorizontalAlignment.Center; mi.VerticalAlignment = VerticalAlignment.Center; }
        grid.IsHitTestVisible = false;
        if (Motion.Enabled)
        {
            var t = new Avalonia.Animation.Transitions { new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(150) } };
            max.Transitions = t;
            grid.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(150) } };
        }
        _squareGrid = grid; _squareMax = max;
        var square = new Border
        {
            Name = "IslandSquare",
            Width = SquareSize, Height = SquareSize, CornerRadius = new CornerRadius(AppHost.Settings.Style == BarStyle.Floating ? 10 : 6),
            Background = _root.Background ?? Brushes.Gray, BorderBrush = _root.BorderBrush, BorderThickness = new Thickness(1),
            Child = new Grid { Children = { grid, max } }, Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(square, "Ledge (minimized). Click Maximize to restore the island; drag to move.");
        Avalonia.Automation.AutomationProperties.SetName(square, "Maximize Ledge");
        UpdateIslandButtons();
        return square;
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
        _start.Children.Insert(0, grip);
        Button Small(MaterialIconKind icon, string tip, Action a)
        {
            var b = new Button { Classes = { "bar" }, Content = U.Icon(icon, Math.Max(13, IconSize - 3)), Padding = ItemPadding, Opacity = 0.7 };
            ToolTip.SetTip(b, tip);
            Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => U.Safe(a);
            return b;
        }
        // Hide/Unhide toggle: always on the island and always clickable, even while the island is faint
        _hideButton = Small(MaterialIconKind.EyeOffOutline, "Hide (make the island transparent)", () => SetIslandHidden(!IslandState.Hidden));
        _end.Children.Add(_hideButton);
        _end.Children.Add(Small(MaterialIconKind.WindowMinimize, "Minimize to a small square", () => SetIslandMinimized(true)));
        UpdateIslandButtons();
    }

    MenuItem IslandMenu()
    {
        MenuItem Item(string header, Action a, bool check = false) { var m = new MenuItem { Header = (check ? "✓ " : "    ") + header }; m.Click += (_, _) => U.Safe(a); return m; }
        var m = new MenuItem { Header = "Floating island", IsVisible = Island };
        if (!Island) return m;
        var s = AppHost.Settings;
        m.Items.Add(IslandState.Hidden ? Item("Unhide (show normally)", () => SetIslandHidden(false)) : Item("Hide (transparent)", () => SetIslandHidden(true)));
        m.Items.Add(IslandState.Minimized ? Item("Maximize (restore the island)", () => SetIslandMinimized(false)) : Item("Minimize to a square", () => SetIslandMinimized(true)));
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

    /// <summary>Sizes the window to the island (or square) and puts it at its saved place. No screen space is reserved.</summary>
    /// <summary>Longest a horizontal island gets, as a part of the screen width (a vertical one: 90% of the height).</summary>
    public const double IslandMaxWidth = 0.75;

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
            Width = Height = SquareSize + 8;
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
            MaxWidth = wa.Width / sc * IslandMaxWidth; // 2.8: at most 75% of the screen; a long space scrolls inside
            SizeToContent = SizeToContent.Width;
        }
        _placePending = true;
        Dispatcher.UIThread.Post(() => { _placePending = false; PlaceIsland(fromSaved: true); }, DispatcherPriority.Background);
    }

    /// <summary>Puts the island at its saved fraction (or keeps its current place after a resize), snapped per the setting.</summary>
    void PlaceIsland(bool fromSaved)
    {
        if (!Island || _dragging || _morphing || (!fromSaved && _placePending)) return;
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
        if (change.Property == ClientSizeProperty && Island && !_morphing && !IslandState.Minimized && ClientSize.Width > 0) _expandedSize = ClientSize;
        if (change.Property == ClientSizeProperty && Island && IsVisible && !_dragging && !_morphing && DockedRect.Width > 0)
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

    /// <summary>Moves the island (or square) to a point, kept on screen. Used by dragging and by tests.</summary>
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
            if (!Island) { StopIslandMotion(); return; }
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
        if (!Island || _morphing || e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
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
        if (!_dragging) { _dragging = true; OpenFlyout?.Hide(); _moveTimer?.Stop(); UpdateIslandButtons(); }
        MoveIslandTo(new PixelPoint(_dragStartWindow.X + dx, _dragStartWindow.Y + dy));
    }

    void OnIslandReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pressed) return;
        _pressed = false;
        e.Pointer.Capture(null);
        _lastInteraction = DateTime.Now;
        if (_dragging) { _dragging = false; SettleIsland(animate: true); UpdateIslandButtons(); return; }
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        ClickSquare();
    }

    /// <summary>
    /// A click (not a drag) on the minimized square. Faint (Hide on): shows it, and the Maximize button appears.
    /// Visible: that click is on the Maximize button, so the island is restored. Hide is never changed.
    /// </summary>
    public void ClickSquare()
    {
        if (!Island || !IslandState.Minimized) return;
        if (IslandState.IsFaded) { IslandState.Click(); return; }
        SetIslandMinimized(false);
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
