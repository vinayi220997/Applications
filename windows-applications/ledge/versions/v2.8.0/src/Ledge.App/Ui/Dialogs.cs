using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Ledge.App.Ui;

/// <summary>Small modal questions ("Install this extension?") with OK / Cancel.</summary>
public static class Dialogs
{
    /// <summary>The dialog showing now (for tests).</summary>
    public static Window? Current { get; private set; }

    public static async Task<bool> ConfirmAsync(Window? owner, string title, string text, string ok = "OK", bool danger = false, string cancel = "Cancel")
    {
        var result = false;
        var w = new Window
        {
            Title = title, Width = 480, SizeToContent = SizeToContent.Height, CanResize = false, ShowInTaskbar = false,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        var okBtn = U.Btn(ok, () => { result = true; w.Close(); }, accent: !danger);
        if (danger) okBtn.Background = new SolidColorBrush(Color.Parse("#C42B1C"));
        if (danger) okBtn.Foreground = Brushes.White;
        AutomationProperties.SetName(okBtn, "Dialog OK");
        var cancelBtn = U.Btn(cancel, () => w.Close());
        AutomationProperties.SetName(cancelBtn, "Dialog Cancel");
        var buttons = U.Row(8, okBtn, cancelBtn);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        w.Content = new Border
        {
            Padding = new Thickness(24),
            Child = U.Col(14, new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, buttons),
        };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        Current = w;
        w.Closed += (_, _) => { if (Current == w) Current = null; };
        if (owner != null && owner.IsVisible) await w.ShowDialog(owner);
        else
        {
            var done = new TaskCompletionSource();
            w.Closed += (_, _) => done.TrySetResult();
            w.Show();
            await done.Task;
        }
        return result;
    }

    /// <summary>Asks for a line of text; null when cancelled.</summary>
    public static async Task<string?> PromptAsync(Window? owner, string title, string text, string initial = "", string ok = "OK")
    {
        string? result = null;
        var w = new Window
        {
            Title = title, Width = 440, SizeToContent = SizeToContent.Height, CanResize = false, ShowInTaskbar = false, Topmost = owner == null,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        var box = new TextBox { Text = initial, MaxLength = 40 };
        AutomationProperties.SetName(box, "Dialog text");
        void Accept() { if (!string.IsNullOrWhiteSpace(box.Text)) { result = box.Text.Trim(); w.Close(); } }
        var okBtn = U.Btn(ok, Accept, accent: true);
        AutomationProperties.SetName(okBtn, "Dialog OK");
        var cancelBtn = U.Btn("Cancel", () => w.Close());
        AutomationProperties.SetName(cancelBtn, "Dialog Cancel");
        var buttons = U.Row(8, okBtn, cancelBtn);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        w.Content = new Border
        {
            Padding = new Thickness(24),
            Child = U.Col(14, new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, box, buttons),
        };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); else if (e.Key == Key.Enter) Accept(); };
        w.Opened += (_, _) => { box.Focus(); box.SelectAll(); };
        Current = w;
        w.Closed += (_, _) => { if (Current == w) Current = null; };
        if (owner != null && owner.IsVisible) await w.ShowDialog(owner);
        else
        {
            var done = new TaskCompletionSource();
            w.Closed += (_, _) => done.TrySetResult();
            w.Show();
            await done.Task;
        }
        return result;
    }
}
