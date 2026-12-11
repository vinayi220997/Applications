using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Pomodoro
public sealed class PomodoroSill : Sill
{
    public override string Id => "pomodoro";
    public override bool IsLive => AppHost.Pomodoro.Phase != PomodoroPhase.Idle;
    public override string Title => "Focus timer";
    public override MaterialIconKind Icon => MaterialIconKind.TimerOutline;

    static PomodoroSill()
    {
        AppHost.Pomodoro.PhaseCompleted += (_, next) =>
            Toast.Show(next == PomodoroPhase.Focus ? "Break's over. Time to focus." : next == PomodoroPhase.LongBreak ? "Great work! Take a long break." : "Focus round done. Take a short break.", seconds: 8);
    }

    public override string? BarText => AppHost.Pomodoro.Phase == PomodoroPhase.Idle ? null
        : (AppHost.Pomodoro.Paused ? "⏸ " : "") + Format(AppHost.Pomodoro.Remaining) + (AppHost.Pomodoro.Phase == PomodoroPhase.Focus ? "" : " break");

    static string Format(TimeSpan t) => $"{(int)t.TotalMinutes:00}:{t.Seconds:00}";

    public override Control CreatePanel()
    {
        var p = AppHost.Pomodoro;
        var time = new TextBlock { FontSize = Ty.X(48), FontWeight = FontWeight.Light, HorizontalAlignment = HorizontalAlignment.Center };
        var phase = U.Text("");
        phase.HorizontalAlignment = HorizontalAlignment.Center;
        var progress = new ProgressBar { Minimum = 0, Maximum = 1, Height = 6 };
        var start = U.Btn("Start", () => { }, MaterialIconKind.Play, accent: true);
        start.Click += (_, _) => { if (p.Phase != PomodoroPhase.Idle && !p.Paused) p.Pause(); else p.Start(); Refresh(); };
        void Refresh()
        {
            time.Text = Format(p.Remaining);
            phase.Text = p.Phase switch
            {
                PomodoroPhase.Idle => $"Ready: {AppHost.Settings.PomodoroWorkMinutes} min focus, {AppHost.Settings.PomodoroShortBreakMinutes} min breaks",
                PomodoroPhase.Focus => $"Focus · round {p.CompletedFocusRounds + 1}",
                PomodoroPhase.ShortBreak => "Short break",
                _ => "Long break",
            } + (p.Paused ? " (paused)" : "");
            progress.Value = p.Progress;
            start.Content = p.Phase != PomodoroPhase.Idle && !p.Paused ? "Pause" : p.Paused ? "Resume" : "Start";
        }
        Refresh();
        var row = U.Row(8, start, U.Btn("Skip", () => { p.Skip(); Refresh(); }, MaterialIconKind.SkipNext), U.Btn("Reset", () => { p.Reset(); Refresh(); }, MaterialIconKind.Restart));
        row.HorizontalAlignment = HorizontalAlignment.Center;
        return U.Live(U.Col(10, time, phase, progress, row, U.Caption($"A long break follows every {AppHost.Settings.PomodoroRoundsBeforeLongBreak} focus rounds. Change the lengths in Settings.")), Refresh);
    }
}
