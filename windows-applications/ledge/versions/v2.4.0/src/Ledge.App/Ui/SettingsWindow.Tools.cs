using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Settings pages for Keep Awake and the screen ruler.</summary>
public sealed partial class SettingsWindow
{
    static AwakeOptions AO => S.Awake;

    static void AwakeChanged()
    {
        AO.Normalize();
        AppHost.Awake.Options = AO;   // raises Changed: saves and refreshes the bar
    }

    Control KeepAwakePage()
    {
        var modes = new[] { "Indefinitely", "For a set time", "Until a time" };
        var defHours = Number(AO.DefaultMinutes / 60, 0, 168, v => { AO.DefaultMinutes = Math.Max(1, v * 60 + AO.DefaultMinutes % 60); AwakeChanged(); });
        var defMins = Number(AO.DefaultMinutes % 60, 0, 59, v => { AO.DefaultMinutes = Math.Max(1, AO.DefaultMinutes / 60 * 60 + v); AwakeChanged(); });
        defHours.SetValue(AutomationProperties.NameProperty, "Default hours");
        defMins.SetValue(AutomationProperties.NameProperty, "Default minutes");

        var presets = new StackPanel { Spacing = 4 };
        void BuildPresets()
        {
            presets.Children.Clear();
            presets.Children.Add(U.Caption("Standard: " + string.Join(", ", KeepAwake.StandardPresets.Select(KeepAwake.Label))));
            foreach (var p in AO.CustomPresets.ToList())
            {
                var edit = U.Number(p, 1, KeepAwake.MaxMinutes, 5);
                edit.Width = 130;
                edit.SetValue(AutomationProperties.NameProperty, $"Preset minutes {p}");
                var cur = p;
                edit.LostFocus += (_, _) => U.Safe(() =>
                {
                    var nv = (int)(edit.Value ?? cur);
                    if (nv == cur) return;
                    if (AppHost.Awake.EditPreset(cur, nv, out var err)) { AwakeChanged(); BuildPresets(); }
                    else { Toast.Show(err, error: true); edit.Value = cur; }
                });
                var del = U.IconButton(MaterialIconKind.Close, "Delete preset", () => { AppHost.Awake.RemovePreset(cur); AwakeChanged(); BuildPresets(); });
                del.SetValue(AutomationProperties.NameProperty, $"Delete preset {p}");
                presets.Children.Add(U.Row(8, new TextBlock { Text = KeepAwake.Label(p), Width = 110, VerticalAlignment = VerticalAlignment.Center }, edit,
                    new TextBlock { Text = "min", VerticalAlignment = VerticalAlignment.Center }, del));
            }
            var add = U.Number(90, 1, KeepAwake.MaxMinutes, 5);
            add.Width = 130;
            add.SetValue(AutomationProperties.NameProperty, "New preset minutes");
            var addBtn = U.Btn("Add preset", () =>
            {
                if (AppHost.Awake.AddPreset((int)(add.Value ?? 0), out var err)) { AwakeChanged(); BuildPresets(); }
                else Toast.Show(err, error: true);
            }, MaterialIconKind.Plus);
            addBtn.SetValue(AutomationProperties.NameProperty, "Add preset");
            presets.Children.Add(U.Row(8, add, new TextBlock { Text = "min", VerticalAlignment = VerticalAlignment.Center }, addBtn));
        }
        BuildPresets();

        var historyCount = U.Caption("");
        void Count() => historyCount.Text = $"{AppHost.Awake.History.Count} sessions saved";
        Count();

        var reset = U.Btn("Reset Keep Awake settings", () =>
        {
            AppHost.Awake.Options = S.Awake = new AwakeOptions();
            AwakeChanged();
            Navigate("awake");
            Toast.Show("Keep Awake settings reset");
        }, MaterialIconKind.Restore);
        reset.SetValue(AutomationProperties.NameProperty, "Reset Keep Awake settings");
        var clear = U.Btn("Clear", () => { AppHost.Awake.ClearHistory(); Navigate("awake"); Toast.Show("Keep Awake history cleared"); });
        clear.SetValue(AutomationProperties.NameProperty, "Clear Keep Awake history");

        return U.Col(6,
            U.Caption("Keeps the PC from sleeping the same way PowerToys Awake does (a Windows power request). The screen saver and lock policies set by your organisation still apply."),
            Header("Defaults"),
            Card(MaterialIconKind.CoffeeOutline, "Default mode", "Used by the bar's quick start and by automatic activation",
                Choice(modes, Math.Max(0, (int)AO.DefaultMode - 1), i => { AO.DefaultMode = (AwakeMode)(i + 1); AwakeChanged(); }).Also(c => c.SetValue(AutomationProperties.NameProperty, "Default mode"))),
            Card(MaterialIconKind.TimerOutline, "Default duration", "For a set time: hours and minutes", U.Row(6, defHours, new TextBlock { Text = "h", VerticalAlignment = VerticalAlignment.Center }, defMins, new TextBlock { Text = "min", VerticalAlignment = VerticalAlignment.Center })),
            Card(MaterialIconKind.MonitorShimmer, "Keep the display on", "Also stop the screen from turning off",
                Switch(AO.KeepDisplayOn, v => { AO.KeepDisplayOn = v; AwakeChanged(); }).Also(t => t.SetValue(AutomationProperties.NameProperty, "Default keep display on"))),
            Header("Presets"),
            presets,
            Header("Turning on and off by itself"),
            Card(MaterialIconKind.Restart, "When Ledge starts", "Carry on with a session that was running, start the default mode, or do nothing",
                Choice(new[] { "Do nothing", "Resume the last session", "Start the default mode" }, (int)AO.OnLedgeStart, i => { AO.OnLedgeStart = (AwakeStartup)i; AwakeChanged(); })
                    .Also(c => c.SetValue(AutomationProperties.NameProperty, "When Ledge starts"))),
            Card(MaterialIconKind.PowerPlugOutline, "Keep awake while plugged in", "Starts the default mode when the charger is connected and stops when it's unplugged",
                Switch(AO.WhilePluggedIn, v => { AO.WhilePluggedIn = v; AwakeChanged(); }).Also(t => t.SetValue(AutomationProperties.NameProperty, "Keep awake while plugged in"))),
            Header("Battery"),
            Card(MaterialIconKind.BatteryOutline, "Stop on battery", "End the session when the PC is unplugged",
                Switch(AO.StopOnBattery, v => { AO.StopOnBattery = v; AwakeChanged(); }).Also(t => t.SetValue(AutomationProperties.NameProperty, "Stop on battery"))),
            Card(MaterialIconKind.BatteryAlertVariantOutline, "Stop when the battery is low", "On battery, stop at this level (0 = never)",
                Number(AO.StopBelowPercent, 0, 95, v => { AO.StopBelowPercent = v; AwakeChanged(); }, 5).Also(n => n.SetValue(AutomationProperties.NameProperty, "Stop below percent"))),
            Header("Notifications"),
            Card(MaterialIconKind.BellOutline, "Warn before the end", "Minutes before a timed session ends (0 = no warning)",
                Number(AO.WarnMinutes, 0, 120, v => { AO.WarnMinutes = v; AwakeChanged(); }).Also(n => n.SetValue(AutomationProperties.NameProperty, "Warn minutes"))),
            Card(MaterialIconKind.BellRingOutline, "Started and stopped messages", "Show a message when Keep Awake turns on or off by itself",
                Switch(AO.NotifyStartStop, v => { AO.NotifyStartStop = v; AwakeChanged(); })),
            Card(MaterialIconKind.TimerSand, "Countdown on the bar", "Show the time left next to the icon",
                Switch(AO.ShowOnBar, v => { AO.ShowOnBar = v; AwakeChanged(); }).Also(t => t.SetValue(AutomationProperties.NameProperty, "Countdown on the bar"))),
            Header("History"),
            Card(MaterialIconKind.History, "Keep history", "Remember when Keep Awake ran and why it ended",
                Switch(AO.KeepHistory, v => { AO.KeepHistory = v; AwakeChanged(); })),
            Card(MaterialIconKind.CalendarRange, "Keep sessions for (days)", "",
                Number(AO.HistoryDays, 1, 365, v => { AO.HistoryDays = v; AwakeChanged(); })),
            Card(MaterialIconKind.DeleteOutline, "Clear history", historyCount.Text ?? "", clear),
            Header("Background"),
            U.Caption("Keep Awake runs inside Ledge, so it keeps working while Ledge is in the tray. Closing Ledge ends the request; with \"Resume the last session\" it carries on next time."),
            reset);
    }

    // ------------------------------------------------------------------ Screen ruler

    static RulerOptions RO => S.Ruler;

    static void RulerChanged()
    {
        RO.Normalize();
        AppHost.SaveSettings();
        RulerWindow.Current?.Relayout();
    }

    Control RulerPage()
    {
        var colors = new (string Name, string Hex)[] { ("Yellow", "#FFD54F"), ("White", "#FFFFFF"), ("Grey", "#9E9E9E"), ("Black", "#212121"), ("Blue", "#64B5F6"), ("Green", "#81C784"), ("Pink", "#F48FB1") };
        var swatches = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (name, hex) in colors)
        {
            var b = new Button
            {
                Width = 28, Height = 28, Margin = new Thickness(0, 0, 6, 0), CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.Parse(hex)),
                BorderBrush = Brushes.Gray, BorderThickness = new Thickness(string.Equals(RO.Color, hex, StringComparison.OrdinalIgnoreCase) ? 3 : 1),
            };
            ToolTip.SetTip(b, name);
            b.SetValue(AutomationProperties.NameProperty, "Colour " + name);
            b.Click += (_, _) => U.Safe(() => { RO.Color = hex; RulerChanged(); Navigate("ruler"); });
            swatches.Children.Add(b);
        }
        var hexField = Field("#RRGGBB", RO.Color, v =>
        {
            if (!Color.TryParse(v, out _) || !v.StartsWith('#')) throw new FormatException("Type a colour like #FFD54F.");
            RO.Color = v.ToUpperInvariant(); RulerChanged();
        }, width: 110);
        hexField.SetValue(AutomationProperties.NameProperty, "Ruler colour");

        var (ppm, source) = RulerWindow.Scale();
        var show = U.Btn(RulerWindow.Current != null ? "Hide ruler" : "Show ruler", () => { RulerWindow.Toggle(); Navigate("ruler"); }, MaterialIconKind.Ruler);
        var clearCal = U.Btn("Clear", () => { RO.CalibratedPxPerMm = 0; RulerChanged(); Navigate("ruler"); });
        clearCal.IsEnabled = RO.CalibratedPxPerMm > 0;
        clearCal.SetValue(AutomationProperties.NameProperty, "Clear ruler calibration");
        var calField = Field("px per mm", RO.CalibratedPxPerMm > 0 ? RO.CalibratedPxPerMm.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "", v =>
        {
            if (v.Length == 0) { RO.CalibratedPxPerMm = 0; RulerChanged(); return; }
            if (!double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) || d is < 0.5 or > 100)
                throw new FormatException("Type pixels per millimetre between 0.5 and 100, or leave it empty.");
            RO.CalibratedPxPerMm = d; RulerChanged();
        }, width: 110);
        calField.SetValue(AutomationProperties.NameProperty, "Pixels per millimetre");

        var reset = U.Btn("Reset ruler settings", () =>
        {
            S.Ruler = new RulerOptions();
            RulerChanged();
            Navigate("ruler");
            Toast.Show("Ruler settings reset");
        }, MaterialIconKind.Restore);
        reset.SetValue(AutomationProperties.NameProperty, "Reset ruler settings");

        return U.Col(6,
            Card(MaterialIconKind.Ruler, "Screen ruler", "Open it from the bar, or here", show),
            Header("Layout"),
            Card(MaterialIconKind.ArrowLeftRight, "Orientation", "How the ruler opens; turn it to any angle on screen",
                Choice(new[] { "Horizontal", "Vertical" }, RO.Angle is >= 45 and < 135 or >= 225 and < 315 ? 1 : 0, i => { RO.DefaultVertical = i == 1; RO.Angle = i == 1 ? 90 : 0; RulerChanged(); })
                    .Also(c => c.SetValue(AutomationProperties.NameProperty, "Ruler orientation"))),
            Card(MaterialIconKind.ArrowExpandHorizontal, "Length (px)", "", Number(RO.Length, 100, 8000, v => { RO.Length = v; RulerChanged(); }, 10).Also(n => n.SetValue(AutomationProperties.NameProperty, "Ruler length"))),
            Card(MaterialIconKind.ArrowExpandVertical, "Thickness (px)", "", Number(RO.Thickness, 32, 200, v => { RO.Thickness = v; RulerChanged(); }, 4).Also(n => n.SetValue(AutomationProperties.NameProperty, "Ruler thickness"))),
            Card(MaterialIconKind.Numeric, "Units", "",
                Choice(new[] { "Pixels (px)", "Millimetres (mm)", "Centimetres (cm)", "Inches (in)" }, (int)RO.Unit, i => { RO.Unit = (RulerUnit)i; RulerChanged(); })
                    .Also(c => c.SetValue(AutomationProperties.NameProperty, "Ruler units"))),
            Header("Look"),
            Card(MaterialIconKind.Palette, "Colour", "", U.Row(8, swatches, hexField)),
            Card(MaterialIconKind.Opacity, "Opacity (%)", "How solid the ruler is",
                Number((int)Math.Round(RO.Opacity * 100), 20, 100, v => { RO.Opacity = v / 100.0; RulerChanged(); }, 5).Also(n => n.SetValue(AutomationProperties.NameProperty, "Ruler opacity"))),
            Card(MaterialIconKind.FormatListNumbered, "Numbers", "Show the numbers along the ruler",
                Switch(RO.ShowLabels, v => { RO.ShowLabels = v; RulerChanged(); }).Also(t => t.SetValue(AutomationProperties.NameProperty, "Ruler numbers"))),
            Card(MaterialIconKind.FormatLineSpacing, "Markings", "Show the tick marks",
                Switch(RO.ShowTicks, v => { RO.ShowTicks = v; RulerChanged(); }).Also(t => t.SetValue(AutomationProperties.NameProperty, "Ruler markings"))),
            Header("Calibration"),
            Card(MaterialIconKind.TapeMeasure, "Scale in use", $"{ppm:0.###} px per mm, from the {source}", null),
            Card(MaterialIconKind.Pencil, "Your calibration (px per mm)", "Calibrate from the ruler's panel with a bank card, paper or coin, or type the value. Empty = use the monitor's size",
                U.Row(6, calField, clearCal)),
            Header("Reset"),
            reset);
    }
}
