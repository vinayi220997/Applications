using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Keep Awake
public sealed class KeepAwakeSill : Sill
{
    public override string Id => "awake";
    public override string Title => "Keep Awake";
    public override MaterialIconKind Icon => MaterialIconKind.CoffeeOutline;
    public override string Description => "Stop the PC from sleeping: until you turn it off, for a while, or until a time";
    public override bool IsLive => AppHost.Awake.Active;

    public override string? BarText
    {
        get
        {
            var a = AppHost.Awake;
            if (!a.Active || !AppHost.Settings.Awake.ShowOnBar) return null;
            if (a.Remaining is not { } r) return "∞";
            return r.TotalHours >= 1 ? $"{(int)r.TotalHours}:{r.Minutes:00}" : $"{r.Minutes}:{r.Seconds:00}";
        }
    }

    /// <summary>The panel's current choices (kept while the popup is closed and reopened).</summary>
    static AwakeMode? s_mode;
    static int? s_minutes;
    static DateTime? s_until;

    public static KeepAwakePanel? LastPanel { get; private set; }

    public override Control CreatePanel() => LastPanel = new KeepAwakePanel();

    public sealed class KeepAwakePanel : StackPanel
    {
        static KeepAwake A => AppHost.Awake;
        static AwakeOptions O => AppHost.Settings.Awake;

        readonly Border _dot = new() { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _state = new() { FontSize = Ty.X(20), FontWeight = FontWeight.SemiBold };
        readonly TextBlock _detail = new() { FontSize = Ty.X(12), Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
        readonly TextBlock _countdown = new() { FontSize = Ty.X(40), FontWeight = FontWeight.Light, HorizontalAlignment = HorizontalAlignment.Center };
        readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1, Height = 6 };
        readonly Dictionary<AwakeMode, ToggleButton> _modeButtons = new();
        readonly NumericUpDown _hours = U.Number(1, 0, 168), _mins = U.Number(0, 0, 59, 5);
        readonly WrapPanel _presets = new() { Orientation = Orientation.Horizontal };
        readonly CalendarDatePicker _date = new() { MinWidth = 150 };
        readonly TimePicker _time = new() { ClockIdentifier = "24HourClock", MinuteIncrement = 5 };
        readonly ToggleSwitch _display = new() { OnContent = "", OffContent = "" };
        readonly StackPanel _timed, _untilBox;
        readonly Button _start, _stop, _extend, _reset;
        readonly StackPanel _history = new() { Spacing = 2 };
        AwakeMode _mode;
        bool _sync;

        public AwakeMode SelectedMode => _mode;
        public int ChosenMinutes => (int)(_hours.Value ?? 0) * 60 + (int)(_mins.Value ?? 0);

        public KeepAwakePanel()
        {
            Spacing = 10;
            _mode = s_mode ?? (A.Active ? A.Mode : O.DefaultMode == AwakeMode.Off ? AwakeMode.Timed : O.DefaultMode);
            SetMinutes(s_minutes ?? (A.Mode == AwakeMode.Timed && A.Duration > TimeSpan.Zero ? (int)A.Duration.TotalMinutes : O.DefaultMinutes));
            var until = s_until ?? A.Until ?? DateTime.Now.AddHours(2);
            _date.SelectedDate = until.Date; _time.SelectedTime = new TimeSpan(until.Hour, until.Minute / 5 * 5, 0);
            _date.DisplayDateStart = DateTime.Today; _date.DisplayDateEnd = DateTime.Today.AddDays(7);
            Avalonia.Automation.AutomationProperties.SetName(_hours, "Hours"); Avalonia.Automation.AutomationProperties.SetName(_mins, "Minutes");
            Avalonia.Automation.AutomationProperties.SetName(_date, "Date"); Avalonia.Automation.AutomationProperties.SetName(_time, "Time");
            Avalonia.Automation.AutomationProperties.SetName(_display, "Keep the display on");
            _hours.MinWidth = 110; _mins.MinWidth = 110;
            _hours.ValueChanged += (_, _) => { if (!_sync) s_minutes = ChosenMinutes; };
            _mins.ValueChanged += (_, _) => { if (!_sync) s_minutes = ChosenMinutes; };
            _date.SelectedDateChanged += (_, _) => s_until = ChosenUntil();
            _time.SelectedTimeChanged += (_, _) => s_until = ChosenUntil();

            // status
            var head = U.Row(10, _dot, _state);
            var status = U.Card(U.Col(6, head, _detail, _countdown, _progress));

            // modes
            var modes = new UniformGrid { Columns = 4 };
            foreach (var (m, label, icon) in new[] { (AwakeMode.Off, "Off", MaterialIconKind.PowerSleep), (AwakeMode.Indefinite, "Indefinite", MaterialIconKind.AllInclusive), (AwakeMode.Timed, "Timed", MaterialIconKind.TimerSandEmpty), (AwakeMode.Until, "Until", MaterialIconKind.ClockOutline) })
            {
                var b = new ToggleButton { Content = U.Col(2, U.Icon(icon, 18).Also(i => i.HorizontalAlignment = HorizontalAlignment.Center), new TextBlock { Text = label, FontSize = Ty.X(12), HorizontalAlignment = HorizontalAlignment.Center }), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(2), Padding = new Thickness(4, 6) };
                Avalonia.Automation.AutomationProperties.SetName(b, "Mode " + label);
                b.Click += (_, _) => U.Safe(() => ChooseMode(m));
                _modeButtons[m] = b;
                modes.Children.Add(b);
            }

            // timed
            var addPreset = U.Btn("Save as preset", () =>
            {
                if (A.AddPreset(ChosenMinutes, out var err)) { AppHost.Settings.Save(); Toast.Show($"Preset {KeepAwake.Label(ChosenMinutes)} added"); RenderPresets(); }
                else Toast.Show(err, error: true);
            }, MaterialIconKind.BookmarkPlusOutline);
            Avalonia.Automation.AutomationProperties.SetName(addPreset, "Save as preset");
            _timed = U.Col(6, U.Row(8, Labeled("Hours", _hours), Labeled("Minutes", _mins)), _presets, addPreset);
            _untilBox = U.Col(6, U.Row(8, Labeled("Date", _date), Labeled("Time", _time)));

            // display
            _display.IsChecked = A.Active ? A.Display : O.KeepDisplayOn;
            _display.IsCheckedChanged += (_, _) => U.Safe(() => { if (_sync) return; if (A.Active) A.SetDisplay(_display.IsChecked == true); Refresh(); });
            var displayRow = new DockPanel();
            var dl = U.Col(1, new TextBlock { Text = "Keep the display on", FontSize = Ty.X(13) }, U.Caption("Off: only the PC stays awake; the screen can still turn off"));
            DockPanel.SetDock(_display, Dock.Right); displayRow.Children.Add(_display); displayRow.Children.Add(dl);

            // controls
            _start = U.Btn("Start", () => DoStart(), MaterialIconKind.Play, accent: true);
            _stop = U.Btn("Stop", () => { A.Stop("Stopped"); Notify("Keep Awake is off. Your PC can sleep normally again."); Refresh(); }, MaterialIconKind.Stop);
            _extend = U.Btn("Extend", () => { }, MaterialIconKind.TimerPlusOutline);
            var ext = new MenuFlyout();
            foreach (var m in new[] { 5, 15, 30, 60, 120 })
                ext.Items.Add(new MenuItem { Header = "+ " + KeepAwake.Label(m), Command = new Cmd(() => { A.Extend(TimeSpan.FromMinutes(m)); Toast.Show($"Extended by {KeepAwake.Label(m)}"); Refresh(); }) });
            _extend.Flyout = ext;
            _reset = U.Btn("Reset", () => { A.Reset(); Toast.Show("Timer started again from " + KeepAwake.Label((int)A.Duration.TotalMinutes)); Refresh(); }, MaterialIconKind.Restart);
            foreach (var (b, n) in new[] { (_start, "Start"), (_stop, "Stop"), (_extend, "Extend"), (_reset, "Reset") }) Avalonia.Automation.AutomationProperties.SetName(b, n);
            var controls = U.Wrap(_start, _stop, _extend, _reset);

            var settings = U.Btn("Settings", () => SettingsWindow.ShowPage("awake"), MaterialIconKind.CogOutline);
            Children.Add(status);
            Children.Add(modes);
            Children.Add(_timed);
            Children.Add(_untilBox);
            Children.Add(displayRow);
            Children.Add(controls);
            Children.Add(U.Separator());
            Children.Add(U.Caption("Recent sessions"));
            Children.Add(_history);
            Children.Add(U.Row(6, U.Btn("Clear history", () => { A.ClearHistory(); RenderHistory(); Toast.Show("Keep Awake history cleared"); }, MaterialIconKind.DeleteSweepOutline), settings));
            RenderPresets();
            RenderHistory();
            Refresh();
            AttachedToVisualTree += (_, _) => { AppHost.Tick += Tick; A.Changed += Changed; };
            DetachedFromVisualTree += (_, _) => { AppHost.Tick -= Tick; A.Changed -= Changed; };
        }

        void Tick() => U.Safe(Refresh);
        void Changed() => Avalonia.Threading.Dispatcher.UIThread.Post(() => { Refresh(); RenderHistory(); });

        static Control Labeled(string label, Control c) => U.Col(2, new TextBlock { Text = label, FontSize = Ty.X(12), Opacity = 0.75 }, c);

        void SetMinutes(int total)
        {
            _sync = true;
            _hours.Value = Math.Min(168, total / 60); _mins.Value = total % 60;
            _sync = false;
            s_minutes = total;
        }

        DateTime? ChosenUntil() => _date.SelectedDate is { } d && _time.SelectedTime is { } t ? d.Date + t : null;

        public void ChooseMode(AwakeMode m)
        {
            _mode = m; s_mode = m;
            if (m == AwakeMode.Off && A.Active) { A.Stop("Stopped"); Notify("Keep Awake is off. Your PC can sleep normally again."); }
            if (m == AwakeMode.Indefinite && !A.Active) DoStart();
            Refresh();
        }

        public void ChoosePreset(int minutes) { SetMinutes(minutes); ChooseMode(AwakeMode.Timed); }

        public void SetUntil(DateTime t) { _date.SelectedDate = t.Date; _time.SelectedTime = new TimeSpan(t.Hour, t.Minute, 0); s_until = t; }

        public bool DoStart()
        {
            try
            {
                switch (_mode)
                {
                    case AwakeMode.Off: A.Stop("Stopped"); break;
                    case AwakeMode.Indefinite: A.Start(AwakeMode.Indefinite, display: _display.IsChecked == true); break;
                    case AwakeMode.Timed:
                        if (ChosenMinutes < 1) throw new ArgumentException("Choose at least 1 minute.");
                        A.Start(AwakeMode.Timed, TimeSpan.FromMinutes(ChosenMinutes), display: _display.IsChecked == true); break;
                    case AwakeMode.Until:
                        A.Start(AwakeMode.Until, until: ChosenUntil() ?? throw new ArgumentException("Choose a date and time."), display: _display.IsChecked == true); break;
                }
                if (A.Active) Notify(A.Mode switch
                {
                    AwakeMode.Indefinite => "Keep Awake is on until you turn it off.",
                    _ => $"Keep Awake is on until {A.Until:t}" + (A.Until?.Date != DateTime.Today ? $" on {A.Until:ddd d MMM}" : "") + ".",
                });
                Refresh();
                return true;
            }
            catch (ArgumentException ex) { Toast.Show(ex.Message, error: true); return false; }
        }

        static void Notify(string msg) { if (O.NotifyStartStop) Toast.Show(msg); }

        void RenderPresets()
        {
            _presets.Children.Clear();
            foreach (var m in A.Presets)
            {
                var custom = O.CustomPresets.Contains(m);
                var b = new Button { Content = KeepAwake.Label(m), Padding = new Thickness(8, 3), Margin = new Thickness(0, 0, 4, 4), FontSize = Ty.X(12) };
                Avalonia.Automation.AutomationProperties.SetName(b, "Preset " + KeepAwake.Label(m));
                b.Click += (_, _) => U.Safe(() => ChoosePreset(m));
                if (!custom) { _presets.Children.Add(b); continue; }
                var x = U.IconButton(MaterialIconKind.Close, "Delete preset " + KeepAwake.Label(m), () => { A.RemovePreset(m); AppHost.Settings.Save(); RenderPresets(); Toast.Show($"Preset {KeepAwake.Label(m)} deleted"); }, 12);
                Avalonia.Automation.AutomationProperties.SetName(x, "Delete preset " + KeepAwake.Label(m));
                x.Padding = new Thickness(2);
                _presets.Children.Add(new Border { Margin = new Thickness(0, 0, 4, 4), Child = U.Row(0, b.Also(bb => bb.Margin = new Thickness(0)), x) });
            }
        }

        void RenderHistory()
        {
            _history.Children.Clear();
            var items = A.History.AsEnumerable().Reverse().Take(5).ToList();
            if (items.Count == 0) { _history.Children.Add(U.Caption(O.KeepHistory ? "No sessions yet." : "History is turned off in Settings.")); return; }
            foreach (var s in items)
                _history.Children.Add(U.Caption($"{s.Started:ddd d MMM, HH:mm} · {s.Mode switch { AwakeMode.Indefinite => "Indefinite", AwakeMode.Timed => "Timed", _ => "Until" }} · {KeepAwake.Format(s.Length)}" +
                    (s.Ended == null ? " · running" : $" · {s.EndReason}") + (s.Display ? " · display on" : "")));
        }

        public void Refresh()
        {
            _sync = true;
            var on = A.Active;
            _dot.Background = on ? new SolidColorBrush(Color.Parse("#2E9E4F")) : new SolidColorBrush(Color.Parse("#888888"));
            _state.Text = on ? "Keeping your PC awake" : "Off";
            _detail.Text = !on ? "Your PC sleeps and the screen turns off as Windows settings say."
                : (A.Until is { } u ? $"Until {u:t}" + (u.Date != DateTime.Today ? $" on {u:ddd d MMM}" : "") : "Until you turn it off")
                  + (A.Display ? " · display stays on" : " · display may turn off") + (A.ByPower ? " · because the PC is plugged in" : "");
            _countdown.Text = on ? (A.Remaining is { } r ? KeepAwake.Format(r) : "∞") : "–";
            _countdown.Opacity = on ? 1 : 0.4;
            _progress.IsVisible = on && A.Until != null;
            _progress.Value = A.Progress;
            foreach (var (m, b) in _modeButtons) b.IsChecked = m == (on ? (_mode == AwakeMode.Off ? A.Mode : _mode) : _mode);
            _timed.IsVisible = _mode == AwakeMode.Timed;
            _untilBox.IsVisible = _mode == AwakeMode.Until;
            if (on) _display.IsChecked = A.Display;
            _start.IsVisible = _mode != AwakeMode.Off;
            _start.Content = U.Row(4, U.Icon(MaterialIconKind.Play, 16), new TextBlock { Text = on ? "Start again" : "Start", VerticalAlignment = VerticalAlignment.Center });
            _stop.IsEnabled = on;
            _extend.IsEnabled = on && A.Until != null;
            _reset.IsEnabled = on && A.Mode == AwakeMode.Timed;
            _sync = false;
        }
    }

    sealed class Cmd : System.Windows.Input.ICommand
    {
        readonly Action _a; public Cmd(Action a) => _a = a;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? p) => true;
        public void Execute(object? p) => U.Safe(_a);
    }
}
