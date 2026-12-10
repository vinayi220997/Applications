using Ledge.App;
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
    static RulerSill()
    {
        ToolHooks.RulerOpen = () => RulerWindow.Current != null;
        ToolHooks.RulerToggle = RulerWindow.Toggle;
        ToolHooks.RulerRelayout = () => RulerWindow.Current?.Relayout();
        ToolHooks.RulerScale = RulerWindow.Scale;
    }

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
