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
    public override bool IsLive => AppHost.Reminders.Reminders.Any(r => !r.Fired);
    public override string Title => "Reminders";
    public override MaterialIconKind Icon => MaterialIconKind.BellOutline;

    public override string? BarText => null;

    string? OldBarText
    {
        get
        {
            var next = AppHost.Reminders.Reminders.Where(r => !r.Fired).OrderBy(r => r.Due).FirstOrDefault();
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
            var active = AppHost.Reminders.Reminders.Where(r => !r.Fired).OrderBy(r => r.Due).Take(4).ToList();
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
        void UpdateWhen() => when.Text = "Will remind at " + DateTime.Now.AddMinutes((double)(minutes.Value ?? 0)).ToString("t");
        minutes.ValueChanged += (_, _) => UpdateWhen();
        UpdateWhen();

        void Render()
        {
            list.Children.Clear();
            foreach (var r in AppHost.Reminders.Reminders.OrderBy(r => r.Due))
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
            if (AppHost.Reminders.Reminders.Count == 0) list.Children.Add(U.Caption("No reminders yet."));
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
        return U.Live(U.Col(8, text, U.Row(8, minutes, U.Text("minutes")), quick, when, U.Btn("Add reminder", Add, MaterialIconKind.BellPlusOutline, accent: true), U.Separator(), list), () => { UpdateWhen(); Render(); });
    }
}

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
        var time = new TextBlock { FontSize = 48, FontWeight = FontWeight.Light, HorizontalAlignment = HorizontalAlignment.Center };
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

// =========================================================================== Units & currency
public sealed class UnitsSill : Sill
{
    public override string Id => "units";
    public override string Title => "Unit & currency converter";
    public override MaterialIconKind Icon => MaterialIconKind.ScaleBalance;

    public override Control CreatePanel()
    {
        var input = U.Input("Try 5 km, 72 °F, 3.5 lb to kg, 100 USD, €20 to INR");
        var results = U.Col(4);
        var status = U.Caption("");
        CancellationTokenSource? cts = null;

        Control ResultRow(string text, string copy)
        {
            var b = new Button { Classes = { "row" }, Content = U.Row(8, U.Icon(MaterialIconKind.ContentCopy, 14), U.Text(text, 14)), HorizontalAlignment = HorizontalAlignment.Stretch };
            ToolTip.SetTip(b, "Copy " + copy);
            b.Click += async (_, _) => await U.Copy(copy, copy);
            return b;
        }

        async Task Update()
        {
            cts?.Cancel();
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            results.Children.Clear();
            status.Text = "";
            var t = input.Text ?? "";
            if (string.IsNullOrWhiteSpace(t)) { status.Text = "Copied text with a quantity is filled in automatically."; return; }

            if (UnitConverter.Parse(t) is { } q)
            {
                var list = q.To != null ? new[] { new Conversion(q.From.Category, UnitConverter.Convert(q.Value, q.From, q.To), q.To) } : UnitConverter.ConvertAll(q.Value, q.From).ToArray();
                var smart = UnitConverter.SmartTarget(q.From);
                status.Text = $"{UnitConverter.Format(q.Value)} {q.From.Symbol} ({q.From.Name}) · {q.From.Category}";
                foreach (var c in list.OrderByDescending(c => c.Unit == smart))
                    results.Children.Add(ResultRow($"{c.Display}   {c.Unit.Name}", UnitConverter.Format(c.Value)));
                return;
            }
            if (CurrencyService.Parse(t) is { } m)
            {
                status.Text = "Loading rates…";
                try
                {
                    var table = await AppHost.Currency.GetRatesAsync(m.From, ct);
                    if (ct.IsCancellationRequested) return;
                    status.Text = $"{m.Amount:#,0.##} {m.From.ToUpperInvariant()} · rates from {table.Date} (fawazahmed0 exchange-api)";
                    var targets = m.To != null ? new List<string> { m.To }
                        : AppHost.Settings.FavoriteCurrencies.Concat(CurrencyService.CommonNames.Keys).Where(c => c != m.From).Distinct().ToList();
                    foreach (var code in targets)
                    {
                        if (!table.Rates.TryGetValue(code, out var rate)) continue;
                        var v = m.Amount * rate;
                        var name = CurrencyService.CommonNames.GetValueOrDefault(code, "");
                        results.Children.Add(ResultRow($"{v:#,0.00} {code.ToUpperInvariant()}   {name}", v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { status.Text = ex.Message; }
                return;
            }
            status.Text = "Type a number followed by a unit or a currency.";
        }

        input.TextChanged += async (_, _) => await Update();
        input.AttachedToVisualTree += async (_, _) =>
        {
            var clip = await AppHost.SuggestedTextAsync();
            if (clip != null && clip.Length < 60 && (UnitConverter.Parse(clip) != null || CurrencyService.Parse(clip) != null)) input.Text = clip.Trim();
            else await Update();
        };
        var cats = U.Caption("Units: " + string.Join(", ", UnitConverter.Categories) + ", plus 150+ currencies (updated daily).");
        return U.Col(8, input, status, results, cats);
    }
}

// =========================================================================== URL tools
public sealed class UrlSill : Sill
{
    public override string Id => "url";
    public override string Title => "Link tools";
    public override MaterialIconKind Icon => MaterialIconKind.LinkVariant;

    public override Control CreatePanel()
    {
        var input = U.Input("https://example.com");
        var qr = new Image { Width = 220, Height = 220, HorizontalAlignment = HorizontalAlignment.Center };
        var shortOut = U.Input("Short link appears here");
        shortOut.IsReadOnly = true;
        var browsers = U.Wrap();
        byte[]? png = null;

        void Update()
        {
            var url = input.Text?.Trim() ?? "";
            var valid = ClipClassifier.IsUrl(url);
            png = valid || url.Length > 0 ? QrTools.Png(url.Length == 0 ? " " : url, 10) : null;
            qr.Source = U.Image(png);
            qr.IsVisible = png != null;
        }
        input.TextChanged += (_, _) => U.Safe(Update);
        input.AttachedToVisualTree += async (_, _) =>
        {
            var clip = await AppHost.SuggestedTextAsync();
            if (clip != null && ClipClassifier.IsUrl(clip)) input.Text = clip.Trim();
        };

        foreach (var b in AppHost.Platform.InstalledBrowsers())
            browsers.Children.Add(U.Btn(b.Name, () => AppHost.Platform.OpenWith(b.Path, input.Text ?? ""), MaterialIconKind.Web));

        async Task Save()
        {
            var sp = App.Bar?.StorageProvider;
            if (sp == null || string.IsNullOrWhiteSpace(input.Text)) return;
            var file = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = "qr-code.png",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("PNG image") { Patterns = new[] { "*.png" } },
                    new FilePickerFileType("JPEG image") { Patterns = new[] { "*.jpg" } },
                    new FilePickerFileType("WebP image") { Patterns = new[] { "*.webp" } },
                    new FilePickerFileType("SVG vector") { Patterns = new[] { "*.svg" } },
                },
            });
            if (file?.TryGetLocalPath() is { } path) { QrTools.Save(input.Text!, path); Toast.Show("Saved " + System.IO.Path.GetFileName(path)); }
        }

        return U.Col(8,
            input,
            U.Wrap(
                U.Btn("Open", () => AppHost.Platform.Open(input.Text ?? ""), MaterialIconKind.OpenInNew, accent: true),
                U.BtnAsync("Shorten", async () => { shortOut.Text = await AppHost.Shortener.ShortenAsync(input.Text ?? ""); await U.Copy(shortOut.Text, "Short link"); }, MaterialIconKind.LinkVariantPlus),
                U.BtnAsync("Copy QR image", async () => { if (png != null) { await AppHost.Platform.SetClipboardImageAsync(QrTools.Png(input.Text ?? "", 20)); Toast.Show("QR code copied"); } }, MaterialIconKind.ContentCopy),
                U.BtnAsync("Save QR…", Save, MaterialIconKind.ContentSaveOutline)),
            shortOut,
            qr,
            browsers.Children.Count > 0 ? U.Col(4, U.Caption("Open in"), browsers) : U.Caption(""),
            U.Caption("Short links use is.gd. QR codes are made on this PC."));
    }
}

// =========================================================================== Images
public sealed class ImageSill : Sill
{
    public override string Id => "image";
    public override string Title => "Image tools";
    public override MaterialIconKind Icon => MaterialIconKind.ImageEditOutline;
    public static readonly List<string> Files = new();

    public override bool AcceptDrop(IReadOnlyList<string> files)
    {
        var images = files.Where(ImageTools.IsImage).ToList();
        if (images.Count == 0) return false;
        Files.Clear();
        Files.AddRange(images);
        return true;
    }

    public override Control CreatePanel()
    {
        var fileList = U.Col(2);
        var result = U.Col(4);
        var width = U.Number(0, 0, 20000); width.Watermark = "auto";
        var height = U.Number(0, 0, 20000); height.Watermark = "auto";
        var percent = U.Number(50, 1, 400);
        var byPercent = new RadioButton { Content = "By percentage", IsChecked = true, GroupName = "rs" };
        var byPixels = new RadioButton { Content = "By pixels", GroupName = "rs" };
        var keep = new CheckBox { Content = "Keep aspect ratio", IsChecked = true };
        var format = U.Combo(new[] { "PNG", "JPEG", "WEBP", "BMP" }, "PNG");
        var quality = U.Number(92, 1, 100);
        var compressQuality = U.Number(80, 1, 100);
        var lossless = new CheckBox { Content = "Lossless (keeps every pixel)", IsChecked = true };

        void RenderFiles()
        {
            fileList.Children.Clear();
            foreach (var f in Files)
            {
                string size;
                try { var (w, h) = ImageTools.Size(f); size = $"{w}×{h}, {Bytes.Format(new FileInfo(f).Length)}"; } catch (Exception ex) { size = ex.Message; }
                fileList.Children.Add(U.Row(6, U.Icon(MaterialIconKind.ImageOutline, 14), U.Text(System.IO.Path.GetFileName(f)), U.Caption(size)));
            }
            if (Files.Count == 0) fileList.Children.Add(U.Caption("Drag images onto the bar, or choose them here."));
        }
        RenderFiles();

        void Done(IEnumerable<string> outputs)
        {
            result.Children.Clear();
            foreach (var o in outputs)
            {
                var b = U.Btn(System.IO.Path.GetFileName(o), () => AppHost.Platform.ShowInFolder(o), MaterialIconKind.FolderOpenOutline);
                result.Children.Add(b);
            }
            Toast.Show("Done. Saved next to the original" + (Files.Count > 1 ? "s." : "."));
        }

        async Task Run(Func<string, string> op)
        {
            if (Files.Count == 0) throw new InvalidOperationException("Choose some images first.");
            var files = Files.ToList();
            var outputs = await Task.Run(() => files.Select(op).ToList());
            Done(outputs);
        }

        var resize = U.BtnAsync("Resize", () => Run(f => byPercent.IsChecked == true
            ? ImageTools.Resize(f, null, null, (double)(percent.Value ?? 100), true)
            : ImageTools.Resize(f, width.Value is > 0 ? (int)width.Value : null, height.Value is > 0 ? (int)height.Value : null, null, keep.IsChecked == true)), MaterialIconKind.Resize, accent: true);
        var convert = U.BtnAsync("Convert", () => Run(f => ImageTools.ConvertTo(f, Enum.Parse<ImageFormat>((string)format.SelectedItem!, true), (int)(quality.Value ?? 92))), MaterialIconKind.SwapHorizontal, accent: true);
        var compress = U.BtnAsync("Compress", () => Run(f =>
        {
            var (o, before, after) = ImageTools.Compress(f, lossless.IsChecked == true ? 100 : (int)(compressQuality.Value ?? 80));
            Avalonia.Threading.Dispatcher.UIThread.Post(() => result.Children.Add(U.Caption($"{System.IO.Path.GetFileName(f)}: {Bytes.Format(before)} → {Bytes.Format(after)}")));
            return o;
        }), MaterialIconKind.ArrowCollapseAll, accent: true);
        var pdf = U.BtnAsync("Combine into PDF", async () =>
        {
            if (Files.Count < 2) throw new InvalidOperationException("Choose at least two images to combine.");
            var files = Files.ToList();
            Done(new[] { await Task.Run(() => ImageTools.CombineToPdf(files)) });
        }, MaterialIconKind.FilePdfBox);

        var tabs = new TabControl
        {
            ItemsSource = new[]
            {
                new TabItem { Header = "Resize", FontSize = 14, Content = U.Col(8, U.Row(12, byPercent, byPixels), U.Row(8, percent, U.Text("%")), U.Row(8, U.Text("W"), width, U.Text("H"), height), keep, resize) },
                new TabItem { Header = "Convert", FontSize = 14, Content = U.Col(8, U.Row(8, U.Text("To"), format), U.Row(8, U.Text("Quality"), quality), U.Caption("Quality applies to JPEG and WEBP."), convert) },
                new TabItem { Header = "Compress", FontSize = 14, Content = U.Col(8, lossless, U.Row(8, U.Text("Quality"), compressQuality), U.Caption("Lossy compression saves PNGs as WEBP."), compress) },
                new TabItem { Header = "PDF", FontSize = 14, Content = U.Col(8, U.Caption("One page per image, in name order."), pdf) },
            },
        };

        return U.Col(8,
            U.Row(8,
                U.BtnAsync("Choose images…", async () =>
                {
                    var picked = await LauncherSill.PickFiles(new[] { new FilePickerFileType("Images") { Patterns = ImageTools.InputExtensions.Select(e => "*" + e).ToArray() } });
                    if (picked.Count > 0) { Files.Clear(); Files.AddRange(picked); RenderFiles(); }
                }, MaterialIconKind.FolderImage),
                U.Btn("Clear", () => { Files.Clear(); RenderFiles(); result.Children.Clear(); })),
            fileList, tabs, result,
            U.Caption("Results are saved beside the originals with _resized, _compressed or a new extension. Nothing is overwritten."));
    }
}
