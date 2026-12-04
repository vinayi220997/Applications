using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Screen ruler
public sealed class RulerSill : Sill
{
    public override string Id => "ruler";
    public override string Title => "Screen ruler";
    public override MaterialIconKind Icon => MaterialIconKind.Ruler;
    public override string Description => "A ruler on top of everything: move, stretch and turn it, in px, mm, cm or inches";
    public override bool IsLive => RulerWindow.Current != null;
    public override bool OpensWindows => true;

    public static RulerPanel? LastPanel { get; private set; }
    public override Control CreatePanel() => LastPanel = new RulerPanel();

    public sealed class RulerPanel : StackPanel
    {
        static RulerOptions O => AppHost.Settings.Ruler;
        readonly Button _toggle;
        readonly NumericUpDown _angle = U.Number(0, 0, 359, 1), _length = U.Number(640, 100, 8000, 10), _mm = U.Number(85.6, 1, 2000, 0.5);
        readonly ComboBox _units = U.Combo(new[] { "Pixels (px)", "Millimetres (mm)", "Centimetres (cm)", "Inches (in)" });
        readonly ComboBox _object = U.Combo(RulerMath.KnownObjects.Select(k => $"{k.Name}: {k.Mm:0.##} mm").Append("Something else (type its length)"));
        readonly TextBlock _scale = U.Caption("");
        bool _sync;

        public RulerPanel()
        {
            Spacing = 8;
            _toggle = U.Btn("Show ruler", () => { RulerWindow.Toggle(); Refresh(); }, MaterialIconKind.Ruler, accent: true);
            _toggle.SetValue(AutomationProperties.NameProperty, "Show ruler");
            Children.Add(_toggle);

            Children.Add(U.Row(6,
                U.Btn("Horizontal", () => SetAngle(0), MaterialIconKind.ArrowLeftRight),
                U.Btn("Vertical", () => SetAngle(90), MaterialIconKind.ArrowUpDown),
                U.Btn("Turn 90°", () => SetAngle(O.Angle + 90), MaterialIconKind.RotateRight)));
            _angle.SetValue(AutomationProperties.NameProperty, "Angle");
            _angle.ValueChanged += (_, _) => { if (!_sync && _angle.Value is { } v) SetAngle((double)v); };
            _length.SetValue(AutomationProperties.NameProperty, "Length");
            _length.ValueChanged += (_, _) => { if (!_sync && _length.Value is { } v) { O.Length = (int)v; Changed(); } };
            _units.SetValue(AutomationProperties.NameProperty, "Units");
            _units.SelectionChanged += (_, _) => { if (!_sync && _units.SelectedIndex >= 0) { O.Unit = (RulerUnit)_units.SelectedIndex; Changed(); } };
            Children.Add(Grid2(("Angle (°)", _angle), ("Length (px)", _length), ("Units", _units)));

            // calibration: lay the ruler over something of known size and stretch it to fit
            Children.Add(U.Separator());
            Children.Add(new TextBlock { Text = "Calibrate", FontWeight = FontWeight.SemiBold });
            Children.Add(_scale);
            Children.Add(U.Caption("Hold a real object against the screen, lay the ruler along it and drag the ruler's end (↔) until it covers it exactly. Then pick the object and press Calibrate."));
            _object.SelectedIndex = 0;
            _object.SetValue(AutomationProperties.NameProperty, "Calibration object");
            _object.SelectionChanged += (_, _) => { if (_object.SelectedIndex is var i && i >= 0 && i < RulerMath.KnownObjects.Length) _mm.Value = (decimal)RulerMath.KnownObjects[i].Mm; };
            _mm.FormatString = "0.##";
            _mm.SetValue(AutomationProperties.NameProperty, "Real length (mm)");
            _mm.ValueChanged += (_, _) => { if (_mm.Value is { } v && _object.SelectedIndex < RulerMath.KnownObjects.Length && Math.Abs((double)v - RulerMath.KnownObjects[Math.Max(0, _object.SelectedIndex)].Mm) > 0.001) _object.SelectedIndex = RulerMath.KnownObjects.Length; };
            Children.Add(_object);
            Children.Add(U.Row(8, new TextBlock { Text = "Real length (mm)", VerticalAlignment = VerticalAlignment.Center }, _mm));
            var calibrate = U.Btn("Calibrate", Calibrate, MaterialIconKind.Check);
            calibrate.SetValue(AutomationProperties.NameProperty, "Calibrate");
            var clear = U.Btn("Clear calibration", () => { O.CalibratedPxPerMm = 0; Changed(); Toast.Show("Calibration cleared"); });
            clear.SetValue(AutomationProperties.NameProperty, "Clear calibration");
            Children.Add(U.Row(6, calibrate, clear));

            Children.Add(U.Separator());
            Children.Add(U.Caption("On the ruler: drag to move • drag ↔ to stretch • drag ⟳ to turn (Shift: 15° steps) • click to set a marker and measure from it • arrows nudge • R turns 90° • U changes units • Esc closes. Right-click for more."));
            Children.Add(U.Btn("Settings", () => SettingsWindow.ShowPage("ruler"), MaterialIconKind.CogOutline));
            U.Live(this, Refresh);
            Refresh();
        }

        static Grid Grid2(params (string Label, Control Ctl)[] rows)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowSpacing = 6, ColumnSpacing = 10 };
            for (var i = 0; i < rows.Length; i++)
            {
                g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var t = new TextBlock { Text = rows[i].Label, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(t, i); Grid.SetRow(rows[i].Ctl, i); Grid.SetColumn(rows[i].Ctl, 1);
                rows[i].Ctl.HorizontalAlignment = HorizontalAlignment.Stretch;
                g.Children.Add(t); g.Children.Add(rows[i].Ctl);
            }
            return g;
        }

        public void SetAngle(double a) { O.Angle = RulerMath.NormalizeAngle(Math.Round(a, 1)); Changed(); }

        public void Calibrate()
        {
            try
            {
                var mm = (double)(_mm.Value ?? 0);
                O.CalibratedPxPerMm = RulerMath.Calibrate(O.Length, mm);
                Changed();
                Toast.Show($"Calibrated: {O.CalibratedPxPerMm:0.###} px per mm");
            }
            catch (ArgumentException ex) { Toast.Show(ex.Message, error: true); }
        }

        static void Changed()
        {
            O.Normalize();
            AppHost.Settings.Save();
            RulerWindow.Current?.Relayout();
        }

        public void Refresh()
        {
            _sync = true;
            try
            {
                var open = RulerWindow.Current != null;
                _toggle.Content = U.Row(8, U.Icon(MaterialIconKind.Ruler, 16), new TextBlock { Text = open ? "Hide ruler" : "Show ruler" });
                _angle.Value = (decimal)O.Angle;
                _length.Value = O.Length;
                _units.SelectedIndex = (int)O.Unit;
                var (ppm, source) = RulerWindow.Scale();
                _scale.Text = $"{ppm:0.###} px per mm ({source})";
            }
            finally { _sync = false; }
        }
    }
}

/// <summary>The ruler itself: a borderless, always-on-top window shaped (on Windows) to the ruler's outline,
/// so clicks around a turned ruler still reach the windows underneath. Sizes are physical screen pixels.</summary>
public sealed class RulerWindow : Window
{
    public static RulerWindow? Current { get; private set; }
    static RulerOptions O => AppHost.Settings.Ruler;

    public static void Toggle() { if (Current != null) Current.Close(); else ShowRuler(); }

    public static RulerWindow ShowRuler()
    {
        if (Current != null) { Current.Activate(); return Current; }
        var w = new RulerWindow();
        Current = w;
        w.Closed += (_, _) => { if (Current == w) Current = null; };
        w.Show();
        w.Relayout();
        w.Activate();
        return w;
    }

    /// <summary>Pixels per mm used now, and where that number comes from.</summary>
    public static (double PxPerMm, string Source) Scale()
    {
        var c = Current?.Center ?? DefaultCenter();
        var scaling = Current?.RenderScaling ?? App.Bar?.RenderScaling ?? 1;
        double? reported = null;
        try { reported = AppHost.Platform.MonitorPxPerMm((int)c.X, (int)c.Y); } catch { }
        var ppm = RulerMath.PxPerMm(O.CalibratedPxPerMm, reported, scaling);
        var src = O.CalibratedPxPerMm > 0 ? "your calibration" : reported is > 0.5 and < 100 ? "size the monitor reports" : "estimated from Windows scaling; calibrate for real sizes";
        return (ppm, src);
    }

    static Point DefaultCenter()
    {
        var s = App.Bar?.Screens.Primary;
        return s == null ? new Point(800, 450) : new Point(s.WorkingArea.Center.X, s.WorkingArea.Center.Y);
    }

    /// <summary>Centre of the ruler on screen, physical px.</summary>
    public Point Center { get; private set; }
    /// <summary>Marker set by a click (distance along the ruler, px), and the pointer's spot along it.</summary>
    public double? Marker { get; private set; }
    public double? Hover { get; private set; }
    public double PxPerMm { get; private set; } = 96 / 25.4;

    enum Drag { None, Move, Resize, Rotate }
    Drag _drag;
    Point _pressScreen, _pressCenter;
    bool _moved;
    double _grabOffset, _grabAngle;
    PixelPoint _pos;
    const double Grip = 22;

    RulerWindow()
    {
        SystemDecorations = SystemDecorations.None;
        Topmost = true; ShowInTaskbar = false; CanResize = false;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Title = "Screen ruler";
        Focusable = true;
        Center = O.X is { } x && O.Y is { } y ? new Point(x, y) : DefaultCenter();
        Content = new RulerSurface(this);
        ContextMenu = BuildMenu();
        ContextRequested += (_, _) => ContextMenu = BuildMenu();
    }

    // ---------------------------------------------------------------- geometry (physical px)
    double Rad => O.Angle * Math.PI / 180;
    Vector Axis => new(Math.Cos(Rad), Math.Sin(Rad));
    Vector Normal => new(-Math.Sin(Rad), Math.Cos(Rad));
    double Scaling => RenderScaling > 0 ? RenderScaling : 1;

    /// <summary>Bounding box of the turned ruler.</summary>
    (double W, double H) Box()
    {
        double c = Math.Abs(Math.Cos(Rad)), s = Math.Abs(Math.Sin(Rad));
        return (Math.Ceiling(O.Length * c + O.Thickness * s) + 2, Math.Ceiling(O.Length * s + O.Thickness * c) + 2);
    }

    /// <summary>Screen point (physical) → (u along the ruler from its 0 end, v across from the ticked edge).</summary>
    public (double U, double V) ToRuler(Point screen)
    {
        var d = screen - Center;
        return (d.X * Axis.X + d.Y * Axis.Y + O.Length / 2.0, d.X * Normal.X + d.Y * Normal.Y + O.Thickness / 2.0);
    }

    public Point FromRuler(double u, double v) => Center + Axis * (u - O.Length / 2.0) + Normal * (v - O.Thickness / 2.0);

    /// <summary>Re-reads the options: size, angle, place, units and window shape.</summary>
    public void Relayout()
    {
        O.Normalize();
        PxPerMm = Scale().PxPerMm;
        var (w, h) = Box();
        Width = w / Scaling; Height = h / Scaling;
        _pos = new PixelPoint((int)Math.Round(Center.X - w / 2), (int)Math.Round(Center.Y - h / 2));
        Position = _pos;
        var corners = new[] { FromRuler(0, 0), FromRuler(O.Length, 0), FromRuler(O.Length, O.Thickness), FromRuler(0, O.Thickness) }
            .Select(p => new PixelPoint((int)Math.Round(p.X - _pos.X), (int)Math.Round(p.Y - _pos.Y))).ToArray();
        try { AppHost.Platform.SetWindowShape(this, corners); } catch (Exception ex) { Log.Error("ruler shape", ex); }
        (Content as Control)?.InvalidateVisual();
        RulerSill.LastPanel?.Refresh();
    }

    void Save()
    {
        O.X = Math.Round(Center.X); O.Y = Math.Round(Center.Y);
        AppHost.Settings.Save();
    }

    public void MoveBy(double dx, double dy) { Center += new Vector(dx, dy); Relayout(); Save(); }
    public void SetAngle(double a) { O.Angle = RulerMath.NormalizeAngle(a); Relayout(); Save(); }
    public void SetLength(double len)
    {
        var zero = FromRuler(0, O.Thickness / 2.0);
        O.Length = (int)Math.Round(Math.Clamp(len, 100, 8000));
        Center = zero + Axis * (O.Length / 2.0);
        Relayout(); Save();
    }
    public void NextUnit() { O.Unit = (RulerUnit)(((int)O.Unit + 1) % 4); Relayout(); Save(); }
    public void SetMarker(double? u) { Marker = u; (Content as Control)?.InvalidateVisual(); }

    /// <summary>Pointer on screen in physical px. The system cursor is used when the platform reports it, so a
    /// drag stays exact while the window itself moves, turns and changes size under the pointer.</summary>
    Point ScreenPoint(PointerEventArgs e)
    {
        var cp = AppHost.Platform.CursorPosition();
        if (cp != default) return new Point(cp.X, cp.Y);
        var p = this.PointToScreen(e.GetPosition(this));
        return new Point(p.X, p.Y);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var sp = ScreenPoint(e);
        var (u, v) = ToRuler(sp);
        _drag = u > O.Length - Grip ? (v < O.Thickness / 2.0 ? Drag.Rotate : Drag.Resize) : Drag.Move;
        _pressScreen = sp; _pressCenter = Center; _moved = false;
        _grabOffset = O.Length - u;   // where on the grip it was taken, so the end doesn't jump
        _grabAngle = Math.Atan2(sp.Y - Center.Y, sp.X - Center.X) * 180 / Math.PI - O.Angle;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var sp = ScreenPoint(e);
        var (u, v) = ToRuler(sp);
        if (_drag == Drag.None)
        {
            Hover = u is >= 0 && u <= O.Length && v >= 0 && v <= O.Thickness ? u : null;
            Cursor = new Cursor(u > O.Length - Grip ? (v < O.Thickness / 2.0 ? StandardCursorType.Hand : StandardCursorType.SizeWestEast) : StandardCursorType.SizeAll);
            (Content as Control)?.InvalidateVisual();
            return;
        }
        if (!_moved && (sp - _pressScreen) is var d && Math.Abs(d.X) + Math.Abs(d.Y) < 3) return;
        _moved = true;
        switch (_drag)
        {
            case Drag.Move:
                Center = _pressCenter + (sp - _pressScreen);
                Relayout();
                break;
            case Drag.Resize:
            {
                var zero = FromRuler(0, O.Thickness / 2.0);
                var along = (sp - zero) is var z ? z.X * Axis.X + z.Y * Axis.Y : 0;
                O.Length = (int)Math.Round(Math.Clamp(along + _grabOffset, 100, 8000));
                Center = zero + Axis * (O.Length / 2.0);
                Relayout();
                break;
            }
            case Drag.Rotate:
            {
                var d2 = sp - Center;
                var a = Math.Atan2(d2.Y, d2.X) * 180 / Math.PI - _grabAngle;
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) a = Math.Round(a / 15) * 15;
                else foreach (var snap in new[] { 0, 90, 180, 270, 360, -90, -180 }) if (Math.Abs(a - snap) < 3) a = snap;
                O.Angle = RulerMath.NormalizeAngle(Math.Round(a, 1));
                Relayout();
                break;
            }
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag == Drag.None) return;
        var drag = _drag;
        _drag = Drag.None;
        e.Pointer.Capture(null);
        if (_moved) Save();
        else if (drag == Drag.Move)
        {
            var (u, _) = ToRuler(ScreenPoint(e));
            SetMarker(Marker is { } m && Math.Abs(m - u) < 4 ? null : Math.Clamp(u, 0, O.Length));
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_drag == Drag.None) { Hover = null; (Content as Control)?.InvalidateVisual(); }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Left: MoveBy(-step, 0); break;
            case Key.Right: MoveBy(step, 0); break;
            case Key.Up: MoveBy(0, -step); break;
            case Key.Down: MoveBy(0, step); break;
            case Key.R: SetAngle(O.Angle + 90); break;
            case Key.H: SetAngle(0); break;
            case Key.V: SetAngle(90); break;
            case Key.U: NextUnit(); break;
            case Key.OemPlus or Key.Add: SetLength(O.Length + step * 10); break;
            case Key.OemMinus or Key.Subtract: SetLength(O.Length - step * 10); break;
            case Key.Escape: if (Marker != null) SetMarker(null); else Close(); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (Current == this) Current = null;
        Save();
        RulerSill.LastPanel?.Refresh();
    }

    ContextMenu BuildMenu()
    {
        MenuItem Item(string text, Action a, bool check = false)
        {
            var m = new MenuItem { Header = text, ToggleType = check ? MenuItemToggleType.Radio : MenuItemToggleType.None, IsChecked = check };
            m.Click += (_, _) => U.Safe(a);
            return m;
        }
        var units = new MenuItem { Header = "Units" };
        foreach (RulerUnit u in Enum.GetValues<RulerUnit>())
        {
            var mi = Item(RulerMath.Symbol(u), () => { O.Unit = u; Relayout(); Save(); }, false);
            mi.ToggleType = MenuItemToggleType.Radio; mi.IsChecked = O.Unit == u;
            units.Items.Add(mi);
        }
        var cal = new MenuItem { Header = "Calibrate to this length" };
        foreach (var k in RulerMath.KnownObjects)
            cal.Items.Add(Item($"{k.Name} ({k.Mm:0.##} mm)", () =>
            {
                try { O.CalibratedPxPerMm = RulerMath.Calibrate(O.Length, k.Mm); Relayout(); Save(); Toast.Show($"Calibrated: {O.CalibratedPxPerMm:0.###} px per mm"); }
                catch (ArgumentException ex) { Toast.Show(ex.Message, error: true); }
            }));
        return new ContextMenu
        {
            Items =
            {
                units,
                Item("Horizontal", () => SetAngle(0)),
                Item("Vertical", () => SetAngle(90)),
                Item("Turn 90°", () => SetAngle(O.Angle + 90)),
                new Separator(),
                cal,
                Item("Clear marker", () => SetMarker(null)),
                Item("Settings…", () => SettingsWindow.ShowPage("ruler")),
                new Separator(),
                Item("Close ruler", Close),
            },
        };
    }

    /// <summary>Draws the ruler body, ticks, labels, the marker and the pointer readout, turned by the angle.</summary>
    sealed class RulerSurface : Control
    {
        readonly RulerWindow _w;
        public RulerSurface(RulerWindow w) { _w = w; }

        public override void Render(DrawingContext ctx)
        {
            var o = O;
            var sc = _w.Scaling;
            var (bw, bh) = _w.Box();
            // ruler space in DIPs: origin at the 0 end on the ticked edge
            var m = Matrix.CreateTranslation(-o.Length / 2.0 / sc, -o.Thickness / 2.0 / sc)
                    * Matrix.CreateRotation(_w.Rad)
                    * Matrix.CreateTranslation(bw / 2 / sc, bh / 2 / sc);
            var baseColor = Color.TryParse(o.Color, out var c) ? c : Color.Parse("#FFD54F");
            var fill = new SolidColorBrush(Color.FromArgb((byte)(o.Opacity * 255), baseColor.R, baseColor.G, baseColor.B));
            var lum = 0.299 * baseColor.R + 0.587 * baseColor.G + 0.114 * baseColor.B;
            var ink = lum > 140 ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xF5, 0xF5, 0xF5);
            var inkBrush = new SolidColorBrush(ink);
            var pen = new Pen(inkBrush, 1 / sc);
            double L = o.Length / sc, T = o.Thickness / sc;
            var face = new Typeface("Segoe UI, Inter, DejaVu Sans");
            using (ctx.PushTransform(m))
            {
                ctx.DrawRectangle(fill, new Pen(new SolidColorBrush(Color.FromArgb(0x90, ink.R, ink.G, ink.B)), 1 / sc), new Rect(0, 0, L, T), 3, 3);
                if (o.ShowTicks || o.ShowLabels)
                    foreach (var t in RulerMath.Ticks(o.Length, o.Unit, _w.PxPerMm))
                    {
                        var x = t.Pos / sc;
                        if (x > L - Grip / sc) break;
                        var len = (t.Level switch { 0 => 0.42, 1 => 0.28, _ => 0.16 }) * T;
                        if (o.ShowTicks) ctx.DrawLine(pen, new Point(x + 0.5 / sc, 0), new Point(x + 0.5 / sc, len));
                        if (o.ShowLabels && t.Label != null)
                        {
                            var ft = new FormattedText(t.Label, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 11, inkBrush);
                            var lx = t.Pos == 0 ? x + 2 : x - ft.Width / 2;
                            ctx.DrawText(ft, new Point(lx, (o.ShowTicks ? len : 2) + 1));
                        }
                    }
                // unit symbol, bottom left
                var sym = new FormattedText(RulerMath.Symbol(o.Unit), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 10, inkBrush);
                ctx.DrawText(sym, new Point(4, T - sym.Height - 2));
                // grips at the far end: ⟳ turn (top half), ↔ stretch (bottom half)
                var g = Grip / sc;
                ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x30, ink.R, ink.G, ink.B)), null, new Rect(L - g, 0, g, T));
                ctx.DrawLine(pen, new Point(L - g, T / 2), new Point(L, T / 2));
                var rot = new FormattedText("⟳", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 13, inkBrush);
                ctx.DrawText(rot, new Point(L - g / 2 - rot.Width / 2, T / 4 - rot.Height / 2));
                var str = new FormattedText("↔", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 13, inkBrush);
                ctx.DrawText(str, new Point(L - g / 2 - str.Width / 2, T * 3 / 4 - str.Height / 2));

                var accent = new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35));
                if (_w.Marker is { } mk)
                    ctx.DrawLine(new Pen(accent, 2 / sc), new Point(mk / sc, 0), new Point(mk / sc, T));
                if (_w.Hover is { } h && h <= o.Length - Grip)
                {
                    var hx = h / sc;
                    ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(0x1E, 0x88, 0xE5)), 1.5 / sc), new Point(hx, 0), new Point(hx, T));
                    var text = RulerMath.Format(h, o.Unit, _w.PxPerMm);
                    if (_w.Marker is { } mk2) text = $"{RulerMath.Format(Math.Abs(h - mk2), o.Unit, _w.PxPerMm)} from marker";
                    var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 12, Brushes.White);
                    var bx = Math.Clamp(hx + 6, 2, Math.Max(2, L - g - ft.Width - 10));
                    var r = new Rect(bx, T - ft.Height - 8, ft.Width + 8, ft.Height + 4);
                    ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xE0, 0x20, 0x20, 0x20)), null, r, 3, 3);
                    ctx.DrawText(ft, new Point(r.X + 4, r.Y + 2));
                }
            }
        }
    }
}
