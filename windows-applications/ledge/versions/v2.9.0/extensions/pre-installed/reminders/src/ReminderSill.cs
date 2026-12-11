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
                    Stroke = new SolidColorBrush(Color.Parse("#F59E0B")), StrokeThickness = 3, StartAngle = -90,
                    SweepAngle = Math.Max(1, (1 - AppHost.Reminders.Progress(r)) * 360), StrokeLineCap = PenLineCap.Round,
                });
                ring.Children.Add(new TextBlock { Text = mins > 99 ? "99+" : mins.ToString(), FontSize = 10, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                var b = new Button { Classes = { "bar" }, Content = ring };
                ToolTip.SetTip(b, $"{r.Text} · {r.Due:t}");
                b.Click += (_, _) => App.Bar?.ShowPanel("reminder");
                p.Children.Add(b);
            }
        }
        Refresh();
        return U.Live(p, Refresh);
    }

    public override Control CreatePanel()
    {
        var text = U.Input("Remind me to…");
        var minutes = U.Number(ReminderService.DefaultMinutes, ReminderService.MinMinutes, ReminderService.MaxMinutes);
        var when = U.Caption("");
        var list = U.Col(6);
        var alarms = U.Col(6);
        string? alarmKey = null;
        void UpdateWhen() => when.Text = "Will remind at " + DateTime.Now.AddMinutes((double)(minutes.Value ?? 0)).ToString("t");
        minutes.ValueChanged += (_, _) => UpdateWhen();
        UpdateWhen();

        void Render()
        {
            list.Children.Clear();
            foreach (var r in AppHost.Reminders.Reminders.Where(r => r.Kind == ReminderKind.Timer).OrderBy(r => r.Due))
            {
                var bar = new ProgressBar { Minimum = 0, Maximum = 1, Value = AppHost.Reminders.Progress(r), Height = 4, MinHeight = 4 };
                var remaining = U.Caption($"{r.Due:t} · {Math.Ceiling(AppHost.Reminders.Remaining(r).TotalMinutes)} min left");
                var row = new DockPanel();
                var x = U.IconButton(MaterialIconKind.Close, "Cancel reminder", () => { AppHost.Reminders.Dismiss(r.Id); Render(); }, 16);
                DockPanel.SetDock(x, Avalonia.Controls.Dock.Right);
                row.Children.Add(x);
                row.Children.Add(U.Col(2, U.Text(r.Text), remaining));
                list.Children.Add(U.Card(U.Col(6, row, bar)));
            }
            if (!AppHost.Reminders.Reminders.Any(r => r.Kind == ReminderKind.Timer)) list.Children.Add(U.Caption("No reminders yet."));

            var key = string.Join("|", AppHost.Reminders.Reminders.Where(r => r.Kind == ReminderKind.Alarm).Select(r => $"{r.Id}{r.Enabled}{r.Due:o}{r.Text}{r.Schedule?.Describe()}{r.Alert?.Emoji}"));
            if (key == alarmKey) return;
            alarmKey = key;
            alarms.Children.Clear();
            foreach (var r in AppHost.Reminders.Reminders.Where(r => r.Kind == ReminderKind.Alarm).OrderBy(r => r.Enabled ? 0 : 1).ThenBy(r => r.Due))
            {
                var on = new ToggleSwitch { IsChecked = r.Enabled, OnContent = "", OffContent = "", MinWidth = 0 };
                Avalonia.Automation.AutomationProperties.SetName(on, "Alarm on " + r.Text);
                on.IsCheckedChanged += (_, _) => U.Safe(() => { AppHost.Reminders.SetEnabled(r.Id, on.IsChecked == true); Render(); });
                var edit = U.IconButton(MaterialIconKind.PencilOutline, "Edit alarm " + r.Text, () => AlarmEditorWindow.Open(r), 16);
                var del = U.IconButton(MaterialIconKind.DeleteOutline, "Delete alarm " + r.Text, () => { AppHost.Reminders.Delete(r.Id); Render(); }, 16);
                var right = U.Row(2, on, edit, del);
                var row = new DockPanel();
                DockPanel.SetDock(right, Avalonia.Controls.Dock.Right);
                row.Children.Add(right);
                var emoji = r.Alert?.Emoji is { Length: > 0 } em ? em + " " : "⏰ ";
                var next = r.Enabled ? $"Next: {r.Due:ddd d MMM}, {r.Due:t}" : "Off";
                row.Children.Add(U.Col(2, U.Text(emoji + r.Text), U.Caption((r.Schedule?.Describe() ?? "") + " · " + next)));
                alarms.Children.Add(U.Card(row));
            }
            if (!AppHost.Reminders.Reminders.Any(r => r.Kind == ReminderKind.Alarm)) alarms.Children.Add(U.Caption("No alarms yet. Alarms ring on a schedule, with their own sound, look and actions."));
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
        var quick = U.Wrap(new[] { 5, 10, 15, 30, 60 }.Select(m => (Control)U.Btn($"{m} min", () => { minutes.Value = m; })).ToArray());
        return U.Live(U.Col(8, text, U.Row(8, minutes, U.Text("minutes")), quick, when, U.Btn("Add reminder", Add, MaterialIconKind.BellPlusOutline, accent: true), U.Separator(), list,
            U.Separator(), U.Row(8, U.Text("Alarms"), U.Btn("New alarm", () => AlarmEditorWindow.Open(), MaterialIconKind.AlarmPlus)), alarms), () => { UpdateWhen(); Render(); });
    }
}
