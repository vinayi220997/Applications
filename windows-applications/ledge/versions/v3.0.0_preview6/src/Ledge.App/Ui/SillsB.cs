using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Full-screen (or popup) alert when a reminder is due: Dismiss, Snooze 5 min, open links.</summary>
public static class ReminderAlert
{
    public static readonly List<Window> Open = new();

    public static void Show(Reminder r)
    {
        var full = AppHost.Settings.ReminderStyle == ReminderStyle.FullScreen;
        var w = new Window
        {
            Title = "Ledge reminder",
            SystemDecorations = SystemDecorations.None,
            Topmost = true,
            ShowInTaskbar = true,
            Background = new SolidColorBrush(Color.Parse(full ? "#E6101018" : "#F0202028")),
            WindowState = full ? WindowState.FullScreen : WindowState.Normal,
            Width = 460,
            SizeToContent = full ? SizeToContent.Manual : SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        var links = U.Wrap(r.Links.Select(l => (Control)U.Btn("Open " + (l.Length > 40 ? l[..40] + "…" : l), () => AppHost.Platform.Open(l), MaterialIconKind.OpenInNew)).ToArray());
        var title = new TextBlock { Text = r.Text, FontSize = full ? 40 : 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, MaxWidth = 900 };
        var sub = new TextBlock { Text = $"Reminder set at {r.Created:t}", Foreground = Brushes.White, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center };
        var dismiss = U.Btn("Dismiss", () => { AppHost.Reminders.Dismiss(r.Id); w.Close(); }, MaterialIconKind.Check, accent: true);
        var snooze = U.Btn($"Snooze {ReminderService.SnoozeMinutes} min", () => { AppHost.Reminders.Snooze(r.Id); w.Close(); }, MaterialIconKind.Sleep);
        var buttons = U.Row(12, dismiss, snooze);
        buttons.HorizontalAlignment = HorizontalAlignment.Center;
        links.HorizontalAlignment = HorizontalAlignment.Center;
        var bell = U.Icon(MaterialIconKind.BellRingOutline, full ? 72 : 40);
        bell.Foreground = Brushes.White;
        bell.HorizontalAlignment = HorizontalAlignment.Center;
        w.Content = new Border
        {
            Padding = new Thickness(32),
            Child = new StackPanel { Spacing = 18, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { bell, title, sub, links, buttons } },
        };
        w.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) { AppHost.Reminders.Dismiss(r.Id); w.Close(); } };
        w.Closed += (_, _) => Open.Remove(w);
        Open.Add(w);
        w.Show();
        w.Activate();
    }
}
