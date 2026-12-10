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

    // ------------------------------------------------------------------ Screenshot

    Control ScreenshotPage()
    {
        var o = S.Screenshot;
        var folder = U.Caption(o.FolderOrDefault);
        var choose = U.BtnAsync("Change…", async () =>
        {
            var f = await LauncherSill.PickFolder();
            if (f == null) return;
            o.Folder = f; Apply(); folder.Text = o.FolderOrDefault;
        }, MaterialIconKind.FolderEditOutline);
        var reset = U.Btn("Reset screenshot settings", () => { S.Screenshot = new ScreenshotOptions(); Apply(); Navigate("screenshot"); Toast.Show("Screenshot settings reset"); }, MaterialIconKind.Restore);
        AutomationProperties.SetName(reset, "Reset screenshot settings");
        return U.Col(6,
            Header("Capturing"),
            Card(MaterialIconKind.TimerOutline, "Delay", "Wait before capturing, to open a menu first",
                Choice(new[] { "No delay", "3 seconds", "5 seconds", "10 seconds" }, o.DelaySeconds switch { 3 => 1, 5 => 2, 10 => 3, _ => 0 }, i => o.DelaySeconds = i switch { 1 => 3, 2 => 5, 3 => 10, _ => 0 })),
            Card(MaterialIconKind.ImageSearchOutline, "Show a preview", "Open the picture to save, copy, edit, share or delete it",
                Switch(o.ShowPreview, v => o.ShowPreview = v).Also(t => AutomationProperties.SetName(t, "Show screenshot preview"))),
            Card(MaterialIconKind.ContentCopy, "Copy to the clipboard", "Every screenshot is also copied",
                Switch(o.CopyToClipboard, v => o.CopyToClipboard = v).Also(t => AutomationProperties.SetName(t, "Copy screenshots"))),
            Card(MaterialIconKind.SelectionMultiple, "Several areas as separate pictures", "Off: one picture, with everything outside the areas left transparent",
                Switch(o.SeparateAreas, v => o.SeparateAreas = v).Also(t => AutomationProperties.SetName(t, "Separate pictures for several areas"))),
            Header("Saving"),
            Card(MaterialIconKind.ContentSaveOutline, "Save automatically", "Off: saved only when you press Save in the preview",
                Switch(o.AutoSave, v => o.AutoSave = v).Also(t => AutomationProperties.SetName(t, "Save screenshots automatically"))),
            Card(MaterialIconKind.FileImageOutline, "Format", "PNG keeps every pixel; JPEG and WEBP are smaller",
                Choice(new[] { "PNG", "JPEG", "WEBP", "BMP" }, (int)o.Format, i => o.Format = (ImageFormat)i).Also(c => AutomationProperties.SetName(c, "Screenshot format"))),
            Card(MaterialIconKind.Tune, "Quality (JPEG, WEBP)", "10–100",
                Number(o.Quality, 10, 100, v => o.Quality = v, 5).Also(n => AutomationProperties.SetName(n, "Screenshot quality"))),
            Card(MaterialIconKind.FolderOutline, "Save in", "", U.Row(6, folder, choose)),
            Header("Reset"),
            reset);
    }

    // ------------------------------------------------------------------ Screen text (OCR)

    Control OcrPage()
    {
        var o = S.Ocr;
        var langs = CaptureService.Languages().ToList();
        var names = new[] { "Automatic" }.Concat(langs.Select(l => $"{l.Name} ({l.Tag})")).ToArray();
        var count = CaptureService.History.Items.Count;
        var clear = U.Btn("Clear", () => { CaptureService.History.Clear(); Navigate("ocr"); Toast.Show("Screen text history cleared"); });
        AutomationProperties.SetName(clear, "Clear OCR history");
        var reset = U.Btn("Reset screen text settings", () => { S.Ocr = new OcrOptions(); Apply(); Navigate("ocr"); Toast.Show("Screen text settings reset"); }, MaterialIconKind.Restore);
        AutomationProperties.SetName(reset, "Reset screen text settings");
        return U.Col(6,
            U.Caption(OperatingSystem.IsWindows()
                ? "Text is read on your PC by Windows' own OCR, in the languages installed in Windows. To add one: Windows Settings › Time & language › Language & region › add the language (its optical character recognition feature comes with it). Nothing is sent anywhere."
                : "Text is read on this computer by Tesseract. Nothing is sent anywhere."),
            Header("Language"),
            Card(MaterialIconKind.Translate, "Default language", langs.Count == 0 ? "No OCR language installed" : $"{langs.Count} installed",
                Choice(names, Math.Max(0, langs.FindIndex(l => l.Tag == o.Language) + 1), i => o.Language = i > 0 ? langs[i - 1].Tag : "").Also(c => AutomationProperties.SetName(c, "Default OCR language"))),
            Card(MaterialIconKind.AutoFix, "Detect the language", "With Automatic: read in each installed language (up to 6) and keep the most believable result. Off: use your Windows display language",
                Switch(o.AutoDetect, v => o.AutoDetect = v).Also(t => AutomationProperties.SetName(t, "Detect OCR language"))),
            Header("Result"),
            Card(MaterialIconKind.ContentCopy, "Copy automatically", "Put the text on the clipboard as soon as it's read",
                Switch(o.AutoCopy, v => o.AutoCopy = v).Also(t => AutomationProperties.SetName(t, "Copy OCR text automatically"))),
            Card(MaterialIconKind.FormatLineSpacing, "Keep line breaks", "Off: lines of a paragraph are joined into one",
                Switch(o.KeepLineBreaks, v => o.KeepLineBreaks = v).Also(t => AutomationProperties.SetName(t, "Keep line breaks"))),
            Header("Tilted and turned text"),
            Card(MaterialIconKind.FormatRotate90, "Level tilted text", "Find the angle of the lines and straighten them before reading (a 4-point polygon is always straightened)",
                Switch(o.Straighten, v => o.Straighten = v).Also(t => AutomationProperties.SetName(t, "Level tilted text"))),
            Card(MaterialIconKind.Rotate3dVariant, "Try sideways and upside-down", "When little text is found, also read the picture turned and keep the best reading",
                Switch(o.TryRotations, v => o.TryRotations = v).Also(t => AutomationProperties.SetName(t, "Try turned text"))),
            Header("History"),
            Card(MaterialIconKind.History, "Keep history", "Remember the text and its picture, so you can open it or read it again later",
                Switch(o.KeepHistory, v => o.KeepHistory = v).Also(t => AutomationProperties.SetName(t, "Keep OCR history"))),
            Card(MaterialIconKind.Counter, "Entries to keep", "", Number(o.HistoryLimit, 5, 500, v => o.HistoryLimit = v, 5)),
            Card(MaterialIconKind.DeleteOutline, "Clear history", $"{count} entries", clear),
            Header("Reset"),
            reset);
    }

    // ------------------------------------------------------------------ Storage & permissions

    Control StoragePage()
    {
        var list = new StackPanel { Spacing = 6 };
        var busy = U.Caption("Measuring…");
        list.Children.Add(busy);
        var folders = new (string Name, string Path, string? Clear)[]
        {
            ("Settings and lists", AppPaths.DataDir, null),
            ("Screenshots", S.Screenshot.FolderOrDefault, null),
            ("Screen text pictures", OcrHistory.ImageDir, "ocr"),
            ("Clipboard pictures", System.IO.Path.Combine(AppPaths.DataDir, "clipboard"), null),
            ("Picture edits", System.IO.Path.Combine(AppPaths.DataDir, "edits"), null),
            ("Logs", System.IO.Path.GetDirectoryName(Log.PathName) ?? AppPaths.DataDir, null),
            ("Temporary files", StorageUsage.TempDir, "temp"),
        };
        async void Measure()
        {
            var usages = await Task.Run(() => folders.Select(f => (f, u: StorageUsage.Measure(f.Name, f.Path))).ToList());
            list.Children.Clear();
            foreach (var (f, u) in usages)
            {
                var buttons = U.Row(6, U.Btn("Open", () => { System.IO.Directory.CreateDirectory(f.Path); AppHost.Platform.Open(f.Path); }));
                if (f.Clear == "temp")
                    buttons.Children.Add(U.Btn("Clear", () => { var freed = StorageUsage.ClearFolder(StorageUsage.TempDir); Toast.Show($"Freed {StorageUsage.Size(freed)}"); Navigate("storage"); }).Also(b => AutomationProperties.SetName(b, "Clear temporary files")));
                list.Children.Add(Card(f.Name == "Temporary files" ? MaterialIconKind.FileClockOutline : MaterialIconKind.FolderOutline, $"{f.Name}: {StorageUsage.Size(u.Bytes)}", $"{u.Files} files • {f.Path}", buttons));
            }
            list.Children.Insert(0, U.Caption($"Ledge uses about {StorageUsage.Size(usages.First(x => x.f.Name == "Settings and lists").u.Bytes + usages.Where(x => x.f.Name is "Screenshots" or "Temporary files").Sum(x => x.u.Bytes))} on this PC (data folder, screenshots and temporary files)."));
        }
        Measure();

        var perms = new StackPanel { Spacing = 6 };
        foreach (var p in AppHost.Platform.Permissions())
            perms.Children.Add(Card(p.Name switch { "Microphone" => MaterialIconKind.MicrophoneOutline, "Screen capture" => MaterialIconKind.MonitorScreenshot, "Notifications" => MaterialIconKind.BellOutline, _ => MaterialIconKind.ShieldCheckOutline },
                $"{p.Name}: {p.Status}", p.Detail, p.SettingsUri != null ? U.Btn("Open Windows settings", () => AppHost.Platform.Open(p.SettingsUri)) : null));

        Control HistoryCard(MaterialIconKind icon, string title, string detail, string name, Action clear) =>
            Card(icon, title, detail, U.Btn("Clear", () => { clear(); Toast.Show(title + " cleared"); Navigate("storage"); }).Also(b => AutomationProperties.SetName(b, name)));

        return U.Col(6,
            Header("Storage"),
            list,
            Header("History"),
            HistoryCard(MaterialIconKind.ClipboardTextClockOutline, "Clipboard history", $"{AppHost.Clipboard.Items.Count} items (pinned ones are kept)", "Clear clipboard history", () => AppHost.Clipboard.Clear()),
            HistoryCard(MaterialIconKind.TextRecognition, "Screen text history", $"{CaptureService.History.Items.Count} entries", "Clear screen text history", () => CaptureService.History.Clear()),
            HistoryCard(MaterialIconKind.CoffeeOutline, "Keep Awake history", $"{AppHost.Awake.History.Count} sessions", "Clear Keep Awake history", () => AppHost.Awake.ClearHistory()),
            Header("Permissions"),
            perms);
    }

    // ------------------------------------------------------------------ Screen recording

    Control RecordingPage()
    {
        var o = S.Recording;
        var folder = U.Caption(o.FolderOrDefault);
        var choose = U.BtnAsync("Change…", async () =>
        {
            var f = await LauncherSill.PickFolder();
            if (f == null) return;
            o.Folder = f; Apply(); folder.Text = o.FolderOrDefault;
        }, MaterialIconKind.FolderEditOutline);
        var reset = U.Btn("Reset recording settings", () => { S.Recording = new RecordingOptions(); Apply(); Navigate("record"); Toast.Show("Recording settings reset"); }, MaterialIconKind.Restore);
        AutomationProperties.SetName(reset, "Reset recording settings");
        var mic = AppHost.Platform.Permissions().FirstOrDefault(p => p.Name == "Microphone");
        return U.Col(6,
            U.Caption("Recordings are MP4 files: H.264 video and AAC sound, encoded by Windows (on the graphics card where it can)."),
            Header("Video"),
            Card(MaterialIconKind.FitToScreenOutline, "Resolution", "Larger areas are scaled down to this height; smaller ones keep their size",
                Choice(new[] { "Original size", "Up to 1080p", "Up to 720p", "Up to 480p" }, (int)o.Resolution, i => o.Resolution = (RecordResolution)i).Also(c => AutomationProperties.SetName(c, "Recording resolution"))),
            Card(MaterialIconKind.Speedometer, "Frames per second", "",
                Choice(RecordingOptions.FpsChoices.Select(f => f + " fps").ToArray(), Array.IndexOf(RecordingOptions.FpsChoices, o.Fps), i => o.Fps = RecordingOptions.FpsChoices[i]).Also(c => AutomationProperties.SetName(c, "Recording frame rate"))),
            Card(MaterialIconKind.Tune, "Quality", "Higher quality makes bigger files",
                Choice(new[] { "Low (small files)", "Medium", "High" }, (int)o.Quality, i => o.Quality = (RecordQuality)i).Also(c => AutomationProperties.SetName(c, "Recording quality"))),
            Card(MaterialIconKind.CursorDefaultOutline, "Show the mouse pointer", "", Switch(o.ShowCursor, v => o.ShowCursor = v)),
            Header("Sound"),
            Card(MaterialIconKind.MicrophoneOutline, "Microphone", mic != null ? "Your default microphone • Windows: " + mic.Status : "Your default microphone",
                Switch(o.Microphone, v => o.Microphone = v).Also(t => AutomationProperties.SetName(t, "Record microphone"))),
            Card(MaterialIconKind.VolumeHigh, "Microphone volume (%)", "", Number(o.MicVolume, 0, 200, v => o.MicVolume = v, 10)),
            Card(MaterialIconKind.SpeakerWireless, "Device audio", "Everything the PC plays through your default speakers or headphones",
                Switch(o.DeviceAudio, v => o.DeviceAudio = v).Also(t => AutomationProperties.SetName(t, "Record device audio"))),
            Card(MaterialIconKind.VolumeMedium, "Device audio volume (%)", "", Number(o.DeviceVolume, 0, 200, v => o.DeviceVolume = v, 10)),
            Header("While recording"),
            Card(MaterialIconKind.Timer3, "Countdown", "3, 2, 1 before recording starts", Switch(o.Countdown, v => o.Countdown = v).Also(t => AutomationProperties.SetName(t, "Recording countdown"))),
            Card(MaterialIconKind.RecordCircleOutline, "Recording indicator", "A small bar with the time, Pause and Stop. It isn't recorded",
                Switch(o.ShowIndicator, v => o.ShowIndicator = v).Also(t => AutomationProperties.SetName(t, "Recording indicator"))),
            Header("After recording"),
            Card(MaterialIconKind.ImageSearchOutline, "Show the recording", "Play, rename, save a copy, share or delete it",
                Switch(o.ShowPreview, v => o.ShowPreview = v).Also(t => AutomationProperties.SetName(t, "Show recording when done"))),
            Card(MaterialIconKind.FolderOutline, "Save in", "", U.Row(6, folder, choose)),
            Header("Reset"),
            reset);
    }
}
