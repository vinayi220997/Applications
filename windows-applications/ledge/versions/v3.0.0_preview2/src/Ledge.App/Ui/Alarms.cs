using Avalonia.Platform.Storage;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>
/// A ringing reminder: popup or full screen, with its sound (looping, at its volume), vibration where a device can, the
/// chosen template, message, emoji, picture and animation (built-in or Lottie). Dismiss can ask for a small task first;
/// Snooze (within its limit), "Remember me later" and "Turn off" each play their own animation before closing.
/// A full-screen alarm with a task can't be closed with Esc or Alt+F4; Windows still allows Ctrl+Alt+Del, the Win key
/// and switching desktops, which no app can block.
/// </summary>
public sealed class AlarmAlertWindow : Window
{
    public static readonly List<AlarmAlertWindow> OpenAlerts = new();
    public static AlarmAlertWindow? Last { get; private set; }

    readonly Reminder _r;
    readonly AlertOptions _o;
    readonly bool _preview;
    readonly DispatcherTimer _tick;
    readonly DateTime _started = DateTime.Now;
    IDisposable? _sound;
    bool _finished;
    readonly Grid _stage = new();
    readonly StackPanel _main;
    readonly TextBlock _note = new() { Opacity = 0.8, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 700 };
    int _sumAnswer;
    public AlarmAction? Outcome { get; private set; }
    public string? AnimationNote { get; private set; }
    public string VibrateNote { get; private set; } = "";
    public bool Preview => _preview;
    public Reminder Reminder => _r;

    /// <summary>The settings that apply: the reminder's own, or (timers) the general reminder settings, which stay silent as before.</summary>
    public static AlertOptions OptionsFor(Reminder r) => r.Alert ?? new AlertOptions
    {
        Style = AppHost.Settings.ReminderStyle == ReminderStyle.FullScreen ? AlertStyle.FullScreen : AlertStyle.Popup,
        Sound = "none", Animation = AlarmAnimation.None, Emoji = "", RingSeconds = 3600, RepeatIfMissed = 0, MaxSnoozes = 20, SnoozeMinutes = ReminderService.SnoozeMinutes,
        OnSuccess = new() { Animation = AlarmAnimation.None }, OnCancel = new() { Animation = AlarmAnimation.None }, OnSnooze = new() { Animation = AlarmAnimation.None }, OnLater = new() { Animation = AlarmAnimation.None },
    };

    public static void Show(Reminder r)
    {
        var o = OptionsFor(r);
        if (o.Style == AlertStyle.Quiet)
        {
            Toast.Show("⏰ " + r.Text + (o.Message.Length > 0 ? " · " + o.Message : ""), seconds: 10);
            AppHost.Reminders.Dismiss(r.Id);
            return;
        }
        new AlarmAlertWindow(r, o, preview: false).Open();
    }

    /// <summary>Test / full-screen preview from the editor: rings and looks the same, but changes nothing.</summary>
    public static AlarmAlertWindow ShowPreview(Reminder draft, AlertOptions o, AlertStyle? style = null)
    {
        var copy = o.Clone(); if (style is { } s) copy.Style = s;
        if (copy.Style == AlertStyle.Quiet) copy.Style = AlertStyle.Popup;
        var w = new AlarmAlertWindow(draft, copy, preview: true);
        w.Open();
        return w;
    }

    AlarmAlertWindow(Reminder r, AlertOptions o, bool preview)
    {
        _r = r; _o = o; _preview = preview;
        var full = o.Style == AlertStyle.FullScreen;
        Title = preview ? "Ledge alarm (preview)" : "Ledge reminder";
        SystemDecorations = SystemDecorations.None;
        Topmost = true; ShowInTaskbar = true;
        WindowState = full ? WindowState.FullScreen : WindowState.Normal;
        Width = 520; SizeToContent = full ? SizeToContent.Manual : SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var (top, bottom, text) = o.Colors();
        Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Parse(top, "#1E293B"), 0), new GradientStop(Parse(bottom, "#0B1120"), 1) },
        };
        var fg = Parse(text, "#FFFFFF");
        Foreground = new SolidColorBrush(fg);
        // buttons follow the alarm's colours: light text means a dark background
        RequestedThemeVariant = (fg.R * 0.299 + fg.G * 0.587 + fg.B * 0.114) > 128 ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        _main = new StackPanel { Spacing = 16, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 900 };
        Build(full);
        _stage.Children.Add(_main);
        Content = new Border { Padding = new Thickness(32), Child = _stage };
        _tick = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => Tick());
        KeyDown += OnKey;
        Closing += (_, e) => { if (!_finished && full && _o.Challenge != DismissChallenge.None && !_preview) e.Cancel = true; };
        Closed += (_, _) => { StopRinging(); OpenAlerts.Remove(this); };
    }

    static Color Parse(string s, string fallback) => Color.TryParse(s, out var c) ? c : Color.Parse(fallback);

    void Open()
    {
        OpenAlerts.Add(this); Last = this;
        Show(); Activate();
        StartRinging();
        _tick.Start();
    }

    void StartRinging()
    {
        string? file = _o.Sound switch
        {
            "none" => null,
            "file" => File.Exists(_o.SoundFile) ? _o.SoundFile : AlarmSounds.File("chime", AppPaths.File("sounds")),
            _ => AlarmSounds.File(_o.Sound, AppPaths.File("sounds")),
        };
        if (_o.Sound == "file" && !File.Exists(_o.SoundFile)) _note.Text = "The chosen music file wasn't found, so the chime plays instead.";
        if (file != null) _sound = AppHost.Platform.PlaySound(file, _o.Volume, _o.LoopSound);
        if (_o.Vibrate) VibrateNote = AppHost.Platform.Vibrate(800);
    }

    void StopRinging() { _sound?.Dispose(); _sound = null; _tick.Stop(); }

    int _shakeAt = -1;
    /// <summary>"Vibration" on a PC: the alert's content gives a short, gentle shake (PCs have no vibration motor).</summary>
    void Shake()
    {
        var sec = (int)(DateTime.Now - _started).TotalSeconds;
        if (sec == _shakeAt || !AppHost.Settings.Animations) return;
        _shakeAt = sec;
        var start = DateTime.Now;
        DispatcherTimer? t = null;
        t = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
        {
            var p = (DateTime.Now - start).TotalMilliseconds / 420.0;
            if (p >= 1 || _finished) { _main.RenderTransform = null; t!.Stop(); return; }
            _main.RenderTransform = new TranslateTransform(7 * Math.Sin(p * Math.PI * 8) * (1 - p), 0);
        });
        t.Start();
    }

    void Tick()
    {
        if (_finished) return;
        var secs = (DateTime.Now - _started).TotalSeconds;
        if (_o.Vibrate && (int)secs % 3 == 0) { AppHost.Platform.Vibrate(800); Shake(); }
        if (secs >= _o.RingSeconds && _r.Kind == ReminderKind.Alarm)
        {
            // nobody answered
            StopRinging();
            if (!_preview)
            {
                var again = AppHost.Reminders.Missed(_r.Id);
                if (again) Toast.Show($"Missed alarm \"{_r.Text}\". It rings again in {_o.SnoozeMinutes} min.", seconds: 8);
                else Toast.Show($"Missed alarm \"{_r.Text}\".", seconds: 8);
            }
            _finished = true; Close();
        }
    }

    Control Picture(bool full)
    {
        Control pic;
        if (!string.IsNullOrWhiteSpace(_o.ImagePath) && File.Exists(_o.ImagePath))
        {
            try { pic = new Image { Source = U.ImageFile(_o.ImagePath), MaxHeight = full ? 260 : 140, MaxWidth = full ? 420 : 300, Stretch = Stretch.Uniform }; }
            catch { pic = Emoji(full); }
        }
        else pic = Emoji(full);
        var shown = AnimatedHost.Make(pic, _o.Animation, _o.LottieFile, out var note, full ? 220 : 140);
        AnimationNote = note;
        if (note != null) _note.Text = note;
        shown.HorizontalAlignment = HorizontalAlignment.Center;
        return shown;
    }

    Control Emoji(bool full)
    {
        if (string.IsNullOrWhiteSpace(_o.Emoji))
        {
            var bell = U.Icon(MaterialIconKind.BellRingOutline, full ? 96 : 48); bell.Foreground = Foreground; return bell;
        }
        return new TextBlock { Text = _o.Emoji, FontSize = full ? 110 : 56, HorizontalAlignment = HorizontalAlignment.Center };
    }

    void Build(bool full)
    {
        _main.Children.Add(Picture(full));
        var title = new TextBlock { Text = _r.Text, FontSize = full ? 44 : 24, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(title, "Alarm title");
        _main.Children.Add(title);
        if (_o.Message.Length > 0) _main.Children.Add(new TextBlock { Text = _o.Message, FontSize = full ? 22 : 15, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.9 });
        var when = _r.Kind == ReminderKind.Alarm ? $"{DateTime.Now:t}" + (_r.Schedule != null ? " · " + _r.Schedule.Describe() : "") : $"Reminder set at {_r.Created:t}";
        _main.Children.Add(new TextBlock { Text = (_preview ? "Preview · " : "") + when, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center });
        var links = U.Wrap(_r.Links.Select(l => (Control)U.Btn("Open " + (l.Length > 40 ? l[..40] + "…" : l), () => AppHost.Platform.Open(l), MaterialIconKind.OpenInNew)).ToArray());
        links.HorizontalAlignment = HorizontalAlignment.Center;
        if (links.Children.Count > 0) _main.Children.Add(links);
        _main.Children.Add(Challenge());
        var others = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, ItemSpacing = 10, LineSpacing = 8 };
        var snoozesLeft = _o.MaxSnoozes - _r.Snoozes;
        var snooze = U.Btn($"Snooze {_o.SnoozeMinutes} min", () => Act(AlarmAction.Snooze), MaterialIconKind.Sleep);
        AutomationProperties.SetName(snooze, "Snooze");
        if (snoozesLeft <= 0) { snooze.IsEnabled = false; ToolTip.SetTip(snooze, "No snoozes left for this alarm."); }
        else if (_r.Kind == ReminderKind.Alarm) ToolTip.SetTip(snooze, $"{snoozesLeft} snooze{(snoozesLeft == 1 ? "" : "s")} left");
        others.Children.Add(snooze);
        var later = U.Btn("Remember me later (" + ReminderSchedule.Duration(_o.LaterMinutes) + ")", () => Act(AlarmAction.Later), MaterialIconKind.ClockOutline);
        AutomationProperties.SetName(later, "Remember me later");
        others.Children.Add(later);
        if (_r.Kind == ReminderKind.Alarm)
        {
            var off = U.Btn("Turn off alarm", () => { if (ChallengeDone()) Act(AlarmAction.Cancel); else _note.Text = "Complete the task above first to turn it off."; }, MaterialIconKind.AlarmOff);
            AutomationProperties.SetName(off, "Turn off alarm");
            others.Children.Add(off);
        }
        _main.Children.Add(others);
        _main.Children.Add(_note);
    }

    // ------------------------------------------------------------------ dismiss task

    Func<bool> _challengeDone = () => true;
    bool ChallengeDone() => _o.Challenge == DismissChallenge.None || _challengeDone();

    Control Challenge()
    {
        var box = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        Button Dismiss() { var b = U.Btn("Dismiss", () => { if (ChallengeDone()) Act(AlarmAction.Success); }, MaterialIconKind.Check, accent: true); AutomationProperties.SetName(b, "Dismiss alarm"); b.HorizontalAlignment = HorizontalAlignment.Center; return b; }
        switch (_o.Challenge)
        {
            case DismissChallenge.Hold:
            {
                var bar = new ProgressBar { Minimum = 0, Maximum = 1, Width = 240, Height = 6 };
                var hold = U.Btn($"Hold for {_o.HoldSeconds} s to dismiss", () => { }, MaterialIconKind.GestureTapHold, accent: true);
                AutomationProperties.SetName(hold, "Hold to dismiss");
                DateTime? down = null; var done = false;
                var t = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (_, _) =>
                {
                    if (down is not { } d || done) return;
                    var k = (DateTime.Now - d).TotalSeconds / _o.HoldSeconds;
                    bar.Value = Math.Min(1, k);
                    if (k >= 1) { done = true; Act(AlarmAction.Success); }
                });
                hold.AddHandler(PointerPressedEvent, (_, _) => { down = DateTime.Now; t.Start(); }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
                hold.AddHandler(PointerReleasedEvent, (_, _) => { if (!done) { down = null; bar.Value = 0; t.Stop(); } }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
                _challengeDone = () => done;
                box.Children.Add(hold); box.Children.Add(bar);
                break;
            }
            case DismissChallenge.TypeWord:
            {
                var input = U.Input($"Type {_o.ChallengeWord}");
                AutomationProperties.SetName(input, "Alarm answer");
                input.Width = 260;
                _challengeDone = () => AlarmChallenge.CheckWord(input.Text, _o.ChallengeWord);
                input.KeyDown += (_, e) => { if (e.Key == Key.Enter && ChallengeDone()) Act(AlarmAction.Success); };
                box.Children.Add(new TextBlock { Text = $"Type \"{_o.ChallengeWord}\" to dismiss", HorizontalAlignment = HorizontalAlignment.Center });
                box.Children.Add(input); box.Children.Add(Dismiss());
                break;
            }
            case DismissChallenge.Math:
            {
                var (q, a) = AlarmChallenge.NewSum(new Random());
                _sumAnswer = a;
                var input = U.Input("Answer");
                AutomationProperties.SetName(input, "Alarm answer");
                input.Width = 160;
                _challengeDone = () => AlarmChallenge.CheckSum(input.Text, _sumAnswer);
                input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { if (ChallengeDone()) Act(AlarmAction.Success); else _note.Text = "Not quite. Try again."; } };
                var question = new TextBlock { Text = q + " = ?", FontSize = Ty.X(26), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
                AutomationProperties.SetName(question, "Alarm sum");
                box.Children.Add(question); box.Children.Add(input); box.Children.Add(Dismiss());
                break;
            }
            default: box.Children.Add(Dismiss()); break;
        }
        return box;
    }

    /// <summary>The sum's answer (for tests).</summary>
    public int SumAnswer => _sumAnswer;

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (_o.Challenge == DismissChallenge.None || _preview) Act(_preview ? AlarmAction.Cancel : AlarmAction.Success);
        else _note.Text = "This alarm needs its task before it goes away.";
    }

    // ------------------------------------------------------------------ actions

    /// <summary>Does what the button says, plays that action's animation, then closes.</summary>
    public void Act(AlarmAction a)
    {
        if (_finished) return;
        if (a == AlarmAction.Snooze && _o.MaxSnoozes - _r.Snoozes <= 0) { _note.Text = "No snoozes left for this alarm."; return; }
        _finished = true;
        Outcome = a;
        StopRinging();
        if (!_preview)
        {
            switch (a)
            {
                case AlarmAction.Success: AppHost.Reminders.Dismiss(_r.Id); break;
                case AlarmAction.Snooze: AppHost.Reminders.Snooze(_r.Id, _o.SnoozeMinutes); break;
                case AlarmAction.Later: AppHost.Reminders.Later(_r.Id, _o.LaterMinutes); break;
                case AlarmAction.Cancel:
                    if (_r.Kind == ReminderKind.Alarm) { AppHost.Reminders.Dismiss(_r.Id); AppHost.Reminders.SetEnabled(_r.Id, false); }
                    else AppHost.Reminders.Dismiss(_r.Id);
                    break;
            }
        }
        var anim = _o.For(a);
        if (anim.Animation == AlarmAnimation.None) { Close(); return; }
        var (label, icon) = a switch
        {
            AlarmAction.Success => ("Done!", "✅"), AlarmAction.Snooze => ($"Snoozed for {_o.SnoozeMinutes} min", "😴"),
            AlarmAction.Later => ($"I'll remind you in {ReminderSchedule.Duration(_o.LaterMinutes)}", "🕑"), _ => ("Alarm turned off", "🔕"),
        };
        var pic = AnimatedHost.Make(new TextBlock { Text = icon, FontSize = Ty.X(90), HorizontalAlignment = HorizontalAlignment.Center }, anim.Animation, anim.LottieFile, out var note, 200);
        if (note != null) AnimationNote = note;
        _stage.Children.Clear();
        _stage.Children.Add(new StackPanel
        {
            Spacing = 16, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Children = { pic, new TextBlock { Text = label, FontSize = Ty.X(28), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center } },
        });
        DispatcherTimer.RunOnce(Close, TimeSpan.FromMilliseconds(1400));
    }
}

/// <summary>Creates or edits an alarm: schedule, sound, notification, snooze, full-screen look and dismiss task,
/// with buttons to test the sound, the notification, vibration and the full-screen alarm.</summary>
public sealed class AlarmEditorWindow : Window
{
    public static AlarmEditorWindow? Last { get; private set; }
    readonly Reminder? _existing;
    readonly ReminderSchedule _s;
    readonly AlertOptions _o;
    readonly TextBox _text = U.Input("What's the alarm for?");
    readonly TextBlock _upcoming = U.Caption("");
    readonly TextBlock _error = new TextBlock { TextWrapping = TextWrapping.Wrap }.Also(t => t.Res(TextBlock.ForegroundProperty, "LedgeDanger"));
    readonly StackPanel _times = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    readonly StackPanel _repeatOptions = new() { Spacing = 6 };
    IDisposable? _testSound;
    public string LastTestNote { get; private set; } = "";
    public bool Saved { get; private set; }
    readonly List<Expander> _sections = new();
    /// <summary>Opens every section (the self-test reaches every control).</summary>
    public void ExpandAll() { foreach (var e in _sections) e.IsExpanded = true; }

    public static AlarmEditorWindow Open(Reminder? existing = null)
    {
        var w = new AlarmEditorWindow(existing);
        Last = w;
        w.Show(); w.Activate();
        return w;
    }

    AlarmEditorWindow(Reminder? existing)
    {
        _existing = existing;
        _s = existing?.Schedule != null ? Clone(existing.Schedule) : new ReminderSchedule { Repeat = RepeatKind.Daily, Times = new() { DateTime.Now.AddMinutes(30).ToString("HH:mm") } };
        _o = existing?.Alert?.Clone() ?? new AlertOptions();
        _text.Text = existing?.Text ?? "";
        AutomationProperties.SetName(_text, "Alarm text");
        Title = existing == null ? "New alarm" : "Edit alarm";
        Width = 620; Height = 760; MinWidth = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = new ScrollViewer { Content = new Border { Padding = new Thickness(20), Child = Body() } }.Res(BackgroundProperty, "LedgeBg");
        Closed += (_, _) => _testSound?.Dispose();
        RenderTimes(); RenderRepeat(); UpdateUpcoming();
    }

    static ReminderSchedule Clone(ReminderSchedule s) => System.Text.Json.JsonSerializer.Deserialize<ReminderSchedule>(System.Text.Json.JsonSerializer.Serialize(s))!;

    static Control Section(string title) => new TextBlock { Text = title, FontSize = Ty.X(16), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0) };
    static Control Labeled(string label, Control c)
    {
        // label column wraps; the control keeps its own column, so long labels never run under it
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("170,*") };
        var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0) };
        c.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetColumn(c, 1);
        g.Children.Add(t); g.Children.Add(c);
        return g;
    }

    NumericUpDown Num(string name, int value, int min, int max, Action<int> set)
    {
        var n = U.Number(value, min, max);
        AutomationProperties.SetName(n, name);
        n.ValueChanged += (_, _) => { if (n.Value is { } v) { set((int)v); UpdateUpcoming(); } };
        return n;
    }

    ComboBox Combo(string name, string[] items, int index, Action<int> set)
    {
        var c = U.Combo(items);
        c.SelectedIndex = Math.Max(0, index);
        AutomationProperties.SetName(c, name);
        c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) { set(c.SelectedIndex); UpdateUpcoming(); } };
        return c;
    }

    CheckBox Check(string text, bool value, Action<bool> set)
    {
        var c = new CheckBox { Content = text, IsChecked = value };
        AutomationProperties.SetName(c, text);
        c.IsCheckedChanged += (_, _) => set(c.IsChecked == true);
        return c;
    }

    TextBox Field(string name, string value, string watermark, Action<string> set)
    {
        var t = U.Input(watermark); t.Text = value; t.MinWidth = 220;
        AutomationProperties.SetName(t, name);
        t.TextChanged += (_, _) => set(t.Text ?? "");
        return t;
    }

    Control FilePick(string name, Func<string> get, Action<string> set, FilePickerFileTypeArray types)
    {
        var shown = U.Caption(Path.GetFileName(get()) is { Length: > 0 } n ? n : "None chosen");
        var pick = U.BtnAsync("Choose…", async () =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = types.Items });
            if (files.FirstOrDefault()?.TryGetLocalPath() is { } p) { set(p); shown.Text = Path.GetFileName(p); }
        }, MaterialIconKind.FolderOpenOutline);
        AutomationProperties.SetName(pick, "Choose " + name);
        var clear = U.IconButton(MaterialIconKind.Close, "Clear " + name, () => { set(""); shown.Text = "None chosen"; }, 14);
        return U.Row(6, pick, shown, clear);
    }

    public sealed record FilePickerFileTypeArray(IReadOnlyList<Avalonia.Platform.Storage.FilePickerFileType> Items);
    static readonly FilePickerFileTypeArray AudioTypes = new(new[] { new Avalonia.Platform.Storage.FilePickerFileType("Music and sounds") { Patterns = new[] { "*.mp3", "*.wav", "*.wma", "*.m4a", "*.aac", "*.flac", "*.ogg" } } });
    static readonly FilePickerFileTypeArray ImageTypes = new(new[] { new Avalonia.Platform.Storage.FilePickerFileType("Pictures") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.gif", "*.webp", "*.bmp" } } });
    static readonly FilePickerFileTypeArray LottieTypes = new(new[] { new Avalonia.Platform.Storage.FilePickerFileType("Lottie animation (JSON)") { Patterns = new[] { "*.json" } } });

    static readonly string[] AnimNames = { "None", "Pulse", "Bounce", "Shake", "Confetti", "Fade", "Lottie file" };

    Control Body()
    {
        // UI1: the editor is grouped into expandable sections (When, Sound, Snooze, Look, Dismissing, Animations, Try it)
        var page = new StackPanel { Spacing = 10 };
        _text.FontSize = Ty.Subtitle; _text.MinHeight = 44;
        page.Children.Add(_text);
        StackPanel col = new() { Spacing = 8 };
        void Begin(string title, string hint, MaterialIconKind icon, bool open)
        {
            col = new StackPanel { Spacing = 8, Margin = new Thickness(0, 6, 0, 4) };
            var ex = Kit.Expandable(title, hint, col, open, icon);
            _sections.Add(ex);
            page.Children.Add(ex);
        }
        // ------------------------------------------------------------ schedule
        Begin("When", "Repeat, times of day, start and end", MaterialIconKind.CalendarRange, true);
        col.Children.Add(Labeled("Repeat", Combo("Repeat", new[] { "Once", "Every day", "Weekdays (Mon–Fri)", "Chosen days", "Every few days", "Every few minutes or hours", "Every month" }, (int)_s.Repeat, i => { _s.Repeat = (RepeatKind)i; RenderRepeat(); })));
        var newTime = U.Input("08:30 or 7pm"); newTime.Width = 120;
        AutomationProperties.SetName(newTime, "New time");
        void AddTime()
        {
            if (!ReminderSchedule.TryTime(newTime.Text, out var t)) { _error.Text = $"\"{newTime.Text}\" isn't a time. Use 08:30, 8:30 pm or 20:30."; return; }
            _error.Text = "";
            var s = ReminderSchedule.FormatTime(t);
            if (!_s.Times.Contains(s)) _s.Times.Add(s);
            _s.Normalize(); newTime.Text = ""; RenderTimes(); UpdateUpcoming();
        }
        newTime.KeyDown += (_, e) => { if (e.Key == Key.Enter) AddTime(); };
        var add = U.Btn("Add time", AddTime, MaterialIconKind.Plus);
        AutomationProperties.SetName(add, "Add time");
        col.Children.Add(new StackPanel { Spacing = 6, Children = { Labeled("Times of day", U.Row(6, newTime, add)), new ScrollViewer { Content = _times, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto } } });
        col.Children.Add(_repeatOptions);
        var start = new CalendarDatePicker { SelectedDate = _s.StartDate };
        AutomationProperties.SetName(start, "Start date");
        start.SelectedDateChanged += (_, _) => { if (start.SelectedDate is { } d) { _s.StartDate = d.Date; UpdateUpcoming(); } };
        var end = new CalendarDatePicker { SelectedDate = _s.EndDate, Watermark = "No end" };
        AutomationProperties.SetName(end, "End date");
        end.SelectedDateChanged += (_, _) => { _s.EndDate = end.SelectedDate?.Date; UpdateUpcoming(); };
        col.Children.Add(Labeled("Starts", start));
        col.Children.Add(Labeled("Ends", end));
        col.Children.Add(_upcoming);
        // ------------------------------------------------------------ sound and notification
        Begin("Sound", "Sound, music file, volume", MaterialIconKind.VolumeHigh, true);
        var soundIds = AlarmSounds.All.Select(a => a.Id).Append("file").ToList();
        col.Children.Add(Labeled("Sound", Combo("Sound", AlarmSounds.All.Select(a => a.Name).Append("Music file…").ToArray(), soundIds.IndexOf(_o.Sound), i => _o.Sound = soundIds[i])));
        col.Children.Add(Labeled("Music file", FilePick("music file", () => _o.SoundFile, p => { _o.SoundFile = p; if (p.Length > 0) _o.Sound = "file"; }, AudioTypes)));
        var vol = new Slider { Minimum = 0, Maximum = 100, Value = _o.Volume, Width = 200 };
        AutomationProperties.SetName(vol, "Volume");
        vol.ValueChanged += (_, _) => _o.Volume = (int)vol.Value;
        col.Children.Add(Labeled("Volume", vol));
        col.Children.Add(Check("Repeat the sound until answered", _o.LoopSound, v => _o.LoopSound = v));
        Begin("Notification and snooze", "Popup or full screen, ring time, snooze limits", MaterialIconKind.BellRingOutline, false);
        col.Children.Add(Labeled("Notification", Combo("Notification type", new[] { "Popup window", "Full screen", "Quiet message only" }, (int)_o.Style, i => _o.Style = (AlertStyle)i)));
        col.Children.Add(Labeled("Rings for (seconds)", Num("Ring duration", _o.RingSeconds, 5, 3600, v => _o.RingSeconds = v)));
        col.Children.Add(Labeled("Snooze (minutes)", Num("Snooze minutes", _o.SnoozeMinutes, 1, 240, v => _o.SnoozeMinutes = v)));
        col.Children.Add(Labeled("Snoozes allowed", Num("Snoozes allowed", _o.MaxSnoozes, 0, 20, v => _o.MaxSnoozes = v)));
        col.Children.Add(Labeled("If missed, ring again", Num("Repeat if missed", _o.RepeatIfMissed, 0, 10, v => _o.RepeatIfMissed = v)));
        col.Children.Add(Labeled("Remember me later (min)", Num("Remember me later minutes", _o.LaterMinutes, 5, 10080, v => _o.LaterMinutes = v)));
        col.Children.Add(Check("Vibrate (connected game controllers; PCs have no vibration motor; the alert window gently shakes instead)", _o.Vibrate, v => _o.Vibrate = v));
        // ------------------------------------------------------------ look
        Begin("Look", "Template, colours, message, emoji, picture, animation", MaterialIconKind.Palette, false);
        col.Children.Add(Labeled("Template", Combo("Template", AlertOptions.Templates, Array.IndexOf(AlertOptions.Templates, _o.Template), i => _o.Template = AlertOptions.Templates[i])));
        col.Children.Add(Labeled("Custom colours", U.Row(6, Field("Background colour", _o.Background, "#101828", v => _o.Background = v).Also(t => t.MinWidth = 100), Field("Text colour", _o.Foreground, "#FFFFFF", v => _o.Foreground = v).Also(t => t.MinWidth = 100))));
        col.Children.Add(Labeled("Message", Field("Alarm message", _o.Message, "Shown under the title", v => _o.Message = v)));
        col.Children.Add(Labeled("Emoji", Field("Alarm emoji", _o.Emoji, "⏰", v => _o.Emoji = v).Also(t => t.MinWidth = 80)));
        col.Children.Add(Labeled("Picture", FilePick("picture", () => _o.ImagePath, p => _o.ImagePath = p, ImageTypes)));
        col.Children.Add(Labeled("Animation", Combo("Animation", AnimNames, (int)_o.Animation, i => _o.Animation = (AlarmAnimation)i)));
        col.Children.Add(Labeled("Lottie animation", FilePick("Lottie animation", () => _o.LottieFile, p => { _o.LottieFile = p; if (p.Length > 0) _o.Animation = AlarmAnimation.Lottie; }, LottieTypes)));
        // ------------------------------------------------------------ dismiss
        Begin("Dismissing", "A small task before the alarm can be dismissed", MaterialIconKind.GestureTapHold, false);
        col.Children.Add(Labeled("To dismiss", Combo("Dismiss task", new[] { "Just press Dismiss", "Hold the button", "Type a word", "Solve a sum" }, (int)_o.Challenge, i => _o.Challenge = (DismissChallenge)i)));
        col.Children.Add(Labeled("Word to type", Field("Word to type", _o.ChallengeWord, "awake", v => _o.ChallengeWord = v)));
        col.Children.Add(Labeled("Hold for (seconds)", Num("Hold seconds", _o.HoldSeconds, 1, 30, v => _o.HoldSeconds = v)));
        col.Children.Add(U.Caption("A full-screen alarm with a task can't be closed with Esc or Alt+F4. Windows still lets you use Ctrl+Alt+Del and the Windows key; no app can block those."));
        Begin("Animations after each action", "Dismissed, turned off, snoozed, later", MaterialIconKind.Animation, false);
        foreach (var (action, label) in new[] { (AlarmAction.Success, "Dismissed (success)"), (AlarmAction.Cancel, "Turned off (cancel)"), (AlarmAction.Snooze, "Snoozed"), (AlarmAction.Later, "Remember me later") })
        {
            var a = _o.For(action);
            col.Children.Add(Labeled(label, U.Row(6, Combo(label + " animation", AnimNames, (int)a.Animation, i => a.Animation = (AlarmAnimation)i),
                FilePick(label + " Lottie", () => a.LottieFile, p => { a.LottieFile = p; if (p.Length > 0) a.Animation = AlarmAnimation.Lottie; }, LottieTypes))));
        }
        col.Children.Add(U.Caption("If a Lottie file can't be played, a built-in animation is shown instead."));
        // ------------------------------------------------------------ tests
        Begin("Try it", "Test the sound, the notification and the full-screen alarm", MaterialIconKind.PlayCircleOutline, true);
        var testSound = U.Btn("Test sound", () =>
        {
            if (_testSound != null) { _testSound.Dispose(); _testSound = null; LastTestNote = "Sound stopped."; return; }
            var file = _o.Sound == "file" ? _o.SoundFile : _o.Sound == "none" ? "" : AlarmSounds.File(_o.Sound, AppPaths.File("sounds"));
            if (string.IsNullOrEmpty(file)) { LastTestNote = "No sound is chosen."; Toast.Show(LastTestNote); return; }
            _testSound = AppHost.Platform.PlaySound(file, _o.Volume, loop: false);
            LastTestNote = _testSound != null ? "Playing " + Path.GetFileName(file) + ". Press again to stop." : "That sound can't be played on this PC.";
            Toast.Show(LastTestNote);
        }, MaterialIconKind.VolumeHigh);
        AutomationProperties.SetName(testSound, "Test sound");
        var testNote = U.Btn("Test notification", () => AlarmAlertWindow.ShowPreview(Draft(), Normalized(), AlertStyle.Popup), MaterialIconKind.BellRingOutline);
        AutomationProperties.SetName(testNote, "Test notification");
        var testVib = U.Btn("Test vibration", () => { LastTestNote = AppHost.Platform.Vibrate(800); Toast.Show(LastTestNote); }, MaterialIconKind.Vibrate);
        AutomationProperties.SetName(testVib, "Test vibration");
        var testFull = U.Btn("Full-screen preview", () => AlarmAlertWindow.ShowPreview(Draft(), Normalized(), AlertStyle.FullScreen), MaterialIconKind.Fullscreen);
        AutomationProperties.SetName(testFull, "Full-screen preview");
        col.Children.Add(U.Wrap(testSound, testNote, testVib, testFull).Also(w => { foreach (var c in w.Children) c.Margin = new Thickness(0, 0, 6, 6); }));
        page.Children.Add(_error);
        var save = U.Btn(_existing == null ? "Create alarm" : "Save alarm", Save, MaterialIconKind.Check, accent: true);
        AutomationProperties.SetName(save, "Save alarm");
        var cancel = U.Btn("Cancel", Close, MaterialIconKind.Close);
        var buttons = U.Row(8, save, cancel);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        page.Children.Add(buttons);
        return page;
    }

    AlertOptions Normalized() { var o = _o.Clone(); o.Normalize(); return o; }
    Reminder Draft() => new() { Text = string.IsNullOrWhiteSpace(_text.Text) ? "Alarm" : _text.Text!, Kind = ReminderKind.Alarm, Schedule = _s, Created = DateTime.Now };

    void RenderTimes()
    {
        _times.Children.Clear();
        foreach (var t in _s.Times)
        {
            var time = t;
            var chip = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 2, 2, 2), Background = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)),
                Child = U.Row(2, U.Text(t, 13), U.IconButton(MaterialIconKind.Close, "Remove " + t, () => { _s.Times.Remove(time); RenderTimes(); UpdateUpcoming(); }, 12)) };
            _times.Children.Add(chip);
        }
        if (_s.Times.Count == 0) _times.Children.Add(U.Caption("No times yet."));
    }

    void RenderRepeat()
    {
        _repeatOptions.Children.Clear();
        if (_s.Repeat is RepeatKind.Weekly or RepeatKind.Interval)
        {
            var days = U.Wrap();
            foreach (var d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday })
            {
                var day = d;
                var c = new CheckBox { Content = d.ToString()[..3], IsChecked = _s.Days.Contains(d), Margin = new Thickness(0, 0, 8, 0) };
                AutomationProperties.SetName(c, "Day " + d);
                c.IsCheckedChanged += (_, _) => { if (c.IsChecked == true) { if (!_s.Days.Contains(day)) _s.Days.Add(day); } else _s.Days.Remove(day); UpdateUpcoming(); };
                days.Children.Add(c);
            }
            _repeatOptions.Children.Add(Labeled(_s.Repeat == RepeatKind.Weekly ? "On" : "Only on (none = every day)", days));
        }
        if (_s.Repeat == RepeatKind.EveryNDays) _repeatOptions.Children.Add(Labeled("Every … days", Num("Every N days", _s.EveryDays, 1, 365, v => _s.EveryDays = v)));
        if (_s.Repeat == RepeatKind.Monthly) _repeatOptions.Children.Add(Labeled("Day of the month", Num("Day of month", _s.DayOfMonth, 1, 31, v => _s.DayOfMonth = v)));
        if (_s.Repeat == RepeatKind.Interval)
        {
            _repeatOptions.Children.Add(Labeled("Every … minutes", Num("Interval minutes", _s.IntervalMinutes, 1, 1440, v => _s.IntervalMinutes = v)));
            _repeatOptions.Children.Add(Labeled("From", Field("Interval from", _s.IntervalFrom, "09:00", v => { _s.IntervalFrom = v; UpdateUpcoming(); }).Also(t => t.MinWidth = 90)));
            _repeatOptions.Children.Add(Labeled("To", Field("Interval to", _s.IntervalTo, "18:00", v => { _s.IntervalTo = v; UpdateUpcoming(); }).Also(t => t.MinWidth = 90)));
        }
        UpdateUpcoming();
    }

    void UpdateUpcoming()
    {
        var s = Clone(_s); s.Normalize();
        if (s.Problem() is { } p) { _upcoming.Text = p; return; }
        var next = s.Upcoming(DateTime.Now, 4);
        _upcoming.Text = next.Count == 0 ? "This schedule has no time left in the future." : s.Describe() + ". Next: " + string.Join(", ", next.Select(d => d.Date == DateTime.Today ? d.ToString("t") : d.ToString("ddd d MMM") + " " + d.ToString("t")));
    }

    public void Save()
    {
        try
        {
            var o = Normalized();
            var check = Clone(_s); check.Normalize();
            if (check.Problem() is { } problem) throw new ArgumentException(problem);
            if (check.Next(DateTime.Now) == null) throw new ArgumentException("That schedule has no time left in the future.");
            if (_existing != null)
            {
                _existing.Text = string.IsNullOrWhiteSpace(_text.Text) ? throw new ArgumentException("Give the alarm a name or message.") : _text.Text!.Trim();
                _existing.Schedule = _s; _existing.Alert = o; _existing.Enabled = true;
                AppHost.Reminders.UpdateAlarm(_existing);
                Toast.Show($"Alarm saved. Next: {_existing.Due:ddd} {_existing.Due:t}");
            }
            else
            {
                var r = AppHost.Reminders.AddAlarm(_text.Text ?? "", _s, o);
                Toast.Show($"Alarm set. Next: {r.Due:ddd} {r.Due:t}");
            }
            Saved = true;
            Close();
        }
        catch (ArgumentException ex) { _error.Text = ex.Message; }
    }
}
