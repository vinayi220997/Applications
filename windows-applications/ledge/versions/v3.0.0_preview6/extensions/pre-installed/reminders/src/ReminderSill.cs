using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Reminders
public sealed class ReminderSill : Sill
{
    public override string Id => "reminder";
    public override bool IsLive => AppHost.Reminders.Reminders.Any(r => !r.Fired && (r.Kind == ReminderKind.Timer || (r.Enabled && r.Due - DateTime.Now < TimeSpan.FromHours(1))));
    public override string Title => "Reminders";
    public override MaterialIconKind Icon => MaterialIconKind.BellOutline;

    public override string? BarText => null;

    string? OldBarText
    {
        get
        {
            var next = AppHost.Reminders.Reminders.Where(r => !r.Fired && r.Kind == ReminderKind.Timer).OrderBy(r => r.Due).FirstOrDefault();
            if (next == null) return null;
            var m = (int)Math.Ceiling(AppHost.Reminders.Remaining(next).TotalMinutes);
            var more = AppHost.Reminders.Reminders.Count(r => !r.Fired) - 1;
            return $"{m} min" + (more > 0 ? $" +{more}" : "");
        }
    }

    /// <summary>Each active reminder as a small progress ring with minutes left; click opens the list.</summary>
    public override Control CreateInline(bool vertical)
    {
        var p = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, Spacing = 2 };
        var shown = "";
        void Refresh()
        {
            var active = AppHost.Reminders.Reminders.Where(r => !r.Fired && (r.Kind == ReminderKind.Timer || (r.Enabled && r.Due - DateTime.Now < TimeSpan.FromHours(1)))).OrderBy(r => r.Due).Take(4).ToList();
            var key = string.Join(",", active.Select(r => r.Id + (int)AppHost.Reminders.Remaining(r).TotalMinutes));
            if (key == shown) return;
            shown = key;
            p.Children.Clear();
            foreach (var r in active)
            {
                var mins = (int)Math.Ceiling(AppHost.Reminders.Remaining(r).TotalMinutes);
                var ring = new Grid { Width = 26, Height = 26 };
                ring.Children.Add(new Avalonia.Controls.Shapes.Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)), StrokeThickness = 3 });
                ring.Children.Add(new Avalonia.Controls.Shapes.Arc
                {
                    Stroke = Win11.Brush("LedgeAccent", new SolidColorBrush(Color.Parse("#F59E0B"))), StrokeThickness = 3, StartAngle = -90,
                    SweepAngle = Math.Max(1, (1 - AppHost.Reminders.Progress(r)) * 360), StrokeLineCap = PenLineCap.Round,
                });
                ring.Children.Add(new TextBlock { Text = mins > 99 ? "99+" : mins.ToString(), FontSize = Ty.X(10), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                var b = new Button { Classes = { "bar" }, Content = ring };
                ToolTip.SetTip(b, $"{r.Text} · {r.Due:t}");
                b.Click += (_, _) => App.Bar?.ShowPanel("reminder");
                p.Children.Add(b);
            }
        }
        Refresh();
        return U.Live(p, Refresh);
    }

    /// <summary>Which tab the panel shows (kept while Ledge runs).</summary>
    static int _tab;

    public override Control CreatePanel()
    {
        // UI1: Reminders and Alarms as two tabs; steppers and quick pills instead of number boxes and button rows
        var text = U.Input("Remind me to…");
        Avalonia.Automation.AutomationProperties.SetName(text, "Reminder text");
        var minutes = U.Number(ReminderService.DefaultMinutes, ReminderService.MinMinutes, ReminderService.MaxMinutes);
        minutes.MinWidth = 140;
        Avalonia.Automation.AutomationProperties.SetName(minutes, "Minutes");
        var when = U.Caption("");
        var list = U.Col(6);
        var alarms = U.Col(6);
        string? alarmKey = null;
        var quickMins = new[] { 5, 10, 15, 30, 60 };
        WrapPanel? quick = null;
        void UpdateWhen() => when.Text = "Rings at " + DateTime.Now.AddMinutes((double)(minutes.Value ?? 0)).ToString("t");
        minutes.ValueChanged += (_, _) =>
        {
            UpdateWhen();
            if (quick != null) foreach (var (b, i) in quick.Children.OfType<Button>().Select((b, i) => (b, i))) b.Classes.Set("selected", quickMins[i] == (int)(minutes.Value ?? 0));
        };
        UpdateWhen();

        void Render()
        {
            list.Children.Clear();
            foreach (var r in AppHost.Reminders.Reminders.Where(r => r.Kind == ReminderKind.Timer).OrderBy(r => r.Due))
            {
                var bar = new ProgressBar { Minimum = 0, Maximum = 1, Value = AppHost.Reminders.Progress(r), Height = 4, MinHeight = 4, CornerRadius = new CornerRadius(2) };
                var remaining = U.Caption($"{r.Due:t} · {Math.Ceiling(AppHost.Reminders.Remaining(r).TotalMinutes)} min left");
                var row = new DockPanel();
                var x = U.IconButton(MaterialIconKind.Close, "Cancel reminder", () => { AppHost.Reminders.Dismiss(r.Id); Render(); }, 15);
                x.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(x, Avalonia.Controls.Dock.Right);
                row.Children.Add(x);
                row.Children.Add(U.Col(2, U.Text(r.Text).Also(t => t.FontWeight = FontWeight.Medium), remaining));
                list.Children.Add(U.Card(U.Col(8, row, bar)));
            }
            if (!AppHost.Reminders.Reminders.Any(r => r.Kind == ReminderKind.Timer))
                list.Children.Add(Kit.Empty(MaterialIconKind.BellOutline, "No reminders running", "Type what to remember, pick when, and press Add."));

            var key = string.Join("|", AppHost.Reminders.Reminders.Where(r => r.Kind == ReminderKind.Alarm).Select(r => $"{r.Id}{r.Enabled}{r.Due:o}{r.Text}{r.Schedule?.Describe()}{r.Alert?.Emoji}"));
            if (key == alarmKey) return;
            alarmKey = key;
            alarms.Children.Clear();
            foreach (var r in AppHost.Reminders.Reminders.Where(r => r.Kind == ReminderKind.Alarm).OrderBy(r => r.Enabled ? 0 : 1).ThenBy(r => r.Due))
            {
                var on = new ToggleSwitch { IsChecked = r.Enabled, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
                Avalonia.Automation.AutomationProperties.SetName(on, "Alarm on " + r.Text);
                on.IsCheckedChanged += (_, _) => U.Safe(() => { AppHost.Reminders.SetEnabled(r.Id, on.IsChecked == true); Render(); });
                var edit = U.IconButton(MaterialIconKind.PencilOutline, "Edit alarm " + r.Text, () => AlarmEditorWindow.Open(r), 15);
                var del = U.IconButton(MaterialIconKind.DeleteOutline, "Delete alarm " + r.Text, () => { AppHost.Reminders.Delete(r.Id); Render(); }, 15);
                // text column wraps; the switch and buttons have their own column, so nothing runs under them
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                var emoji = r.Alert?.Emoji is { Length: > 0 } em ? em + " " : "";
                var next = r.Enabled ? $"next {r.Due:ddd d MMM}, {r.Due:t}" : "Off";
                var time = r.Schedule?.Times is { Count: > 0 } ts ? string.Join(", ", ts.Take(3)) + (ts.Count > 3 ? "…" : "") : r.Due.ToString("t");
                var left = U.Col(1,
                    new TextBlock { Text = time, FontSize = Ty.X(22), FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.Also(t => { if (!r.Enabled) t.Classes.Add("secondary"); }),
                    U.Text(emoji + r.Text).Also(t => t.FontWeight = FontWeight.Medium),
                    U.Caption((r.Schedule?.Describe() ?? "") + " · " + next));
                left.Margin = new Thickness(0, 0, 8, 0);
                var right = U.Row(0, edit, del, on);
                right.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(right, 1);
                g.Children.Add(left); g.Children.Add(right);
                var card = U.Card(g);
                alarms.Children.Add(card);
            }
            if (!AppHost.Reminders.Reminders.Any(r => r.Kind == ReminderKind.Alarm))
                alarms.Children.Add(Kit.Empty(MaterialIconKind.AlarmPlus, "No alarms yet", "Alarms ring on a schedule, with their own sound, look and actions.",
                    Kit.Tonal("New alarm", () => AlarmEditorWindow.Open(), MaterialIconKind.AlarmPlus)));
        }
        Render();

        void Add()
        {
            var r = AppHost.Reminders.Add(text.Text ?? "", (int)(minutes.Value ?? ReminderService.DefaultMinutes));
            text.Text = "";
            Toast.Show($"Reminder set for {r.Due:t}");
            Render();
        }
        text.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) U.Safe(Add); };
        quick = Kit.Pills(quickMins.Select(m => m < 60 ? $"{m}m" : "1h").ToList(), Array.IndexOf(quickMins, (int)(minutes.Value ?? 0)), i => minutes.Value = quickMins[i]);
        foreach (var (b, i) in quick.Children.OfType<Button>().Select((b, i) => (b, i))) Avalonia.Automation.AutomationProperties.SetName(b, $"{quickMins[i]} min");

        var remindersTab = U.Col(Look.Gap,
            text,
            U.Row(10, U.Text("In"), minutes, U.Text("min")).Also(r => { foreach (var c in r.Children) c.VerticalAlignment = VerticalAlignment.Center; }),
            quick, when,
            Kit.Primary("Add reminder", Add, MaterialIconKind.BellPlusOutline),
            Kit.Section("Running", list));
        var newAlarm = Kit.Tonal("New alarm", () => AlarmEditorWindow.Open(), MaterialIconKind.AlarmPlus);
        Avalonia.Automation.AutomationProperties.SetName(newAlarm, "New alarm");
        var alarmsTab = U.Col(Look.Gap,
            new DockPanel { Children = { newAlarm.Also(b => DockPanel.SetDock(b, Avalonia.Controls.Dock.Right)), Kit.Secondary("Alarms ring on a schedule, even full screen.").Also(t => t.VerticalAlignment = VerticalAlignment.Center) } },
            alarms);
        var body = new Panel { Children = { remindersTab, alarmsTab } };
        void Show(int i)
        {
            _tab = i;
            remindersTab.IsVisible = i == 0; alarmsTab.IsVisible = i == 1;
            Motion.In(i == 0 ? remindersTab : alarmsTab, i == 0 ? -8 : 8, 0);
        }
        var tabs = Kit.Segments(new[] { "Reminders", "Alarms" }, _tab, Show, new[] { MaterialIconKind.BellOutline, MaterialIconKind.AlarmPlus });
        Avalonia.Automation.AutomationProperties.SetName(tabs.Buttons[1], "Alarms tab");
        Avalonia.Automation.AutomationProperties.SetName(tabs.Buttons[0], "Reminders tab");
        remindersTab.IsVisible = _tab == 0; alarmsTab.IsVisible = _tab == 1;
        return U.Live(U.Col(Look.Gap, tabs, body), () => { UpdateWhen(); Render(); });
    }
}
