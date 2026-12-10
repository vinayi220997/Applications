using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ledge.App.Platform;
using Ledge.Core;
using Material.Icons;
using SkiaSharp;

namespace Ledge.App.Ui;

/// <summary>The one running screen recording: start (area or full screen), pause, resume, stop.</summary>
public static class RecordingService
{
    static RecordingOptions O => AppHost.Settings.Recording;
    public static IScreenRecorder? Current { get; private set; }
    public static string? CurrentPath { get; private set; }
    public static bool Starting { get; private set; }
    public static bool Recording => Current != null;
    public static bool Paused => Current?.Paused == true;
    public static TimeSpan Elapsed => Current?.Elapsed ?? TimeSpan.Zero;
    public static string LastAudioNote { get; private set; } = "";
    /// <summary>The window being recorded (window recordings), for the panel.</summary>
    public static string? WindowTitle { get; private set; }
    /// <summary>The last finished recording (for the self-test and the panel).</summary>
    public static string? LastFile { get; private set; }
    public static event Action? Changed;

    static void Raise() => Dispatcher.UIThread.Post(() => { Changed?.Invoke(); RecordingSill.LastPanel?.Refresh(); RecordingIndicator.Current?.Refresh(); });

    /// <summary>The screen under the pointer (or the main one), physical px.</summary>
    public static PixelRect ScreenArea()
    {
        var screens = App.Bar?.Screens;
        var cur = AppHost.Platform.CursorPosition();
        var s = (cur != default ? screens?.ScreenFromPoint(cur) : null) ?? screens?.Primary ?? screens?.All.FirstOrDefault();
        return s?.Bounds ?? new PixelRect(0, 0, 1920, 1080);
    }

    /// <summary>Starts recording: full screen (the screen under the pointer), a chosen screen, an area, or one window, which
    /// keeps being recorded while you work in other windows in front of it.</summary>
    public static async Task<bool> StartAsync(CaptureKind kind, PixelRect? area = null)
    {
        if (Current != null || Starting) return false;
        Starting = true;
        try
        {
            App.Bar?.OpenFlyout?.Hide();
            await Task.Delay(250);
            PixelRect rect;
            var window = IntPtr.Zero;
            if (area is { } given) rect = given;
            else if (kind == CaptureKind.FullScreen) rect = ScreenArea();
            else
            {
                var vs = CaptureService.VirtualScreen();
                using var full = AppHost.Platform.CaptureScreen(vs);
                if (full == null) { Toast.Show("Ledge couldn't capture the screen.", error: true); return false; }
                var options = new SelectionOptions
                {
                    Tool = kind switch { CaptureKind.Window => SelectTool.Window, CaptureKind.Monitor => SelectTool.Screen, _ => SelectTool.Rectangle },
                    Tools = new[] { SelectTool.Rectangle, SelectTool.Window, SelectTool.Screen },
                    Multiple = false, OkText = "Record",
                };
                if (await AreaOverlay.PickSelectionAsync(full, vs, options) is not { } sel) return false;
                rect = sel.Window?.Bounds ?? sel.Screen ?? sel.ExtentRect;
                if (sel.Window != null) window = sel.Window.Handle;
            }
            WindowTitle = window != IntPtr.Zero ? AppHost.Platform.VisibleWindows().FirstOrDefault(w => w.Handle == window)?.Title : null;
            // even size for H.264
            rect = new PixelRect(rect.X, rect.Y, Math.Max(2, rect.Width & ~1), Math.Max(2, rect.Height & ~1));
            if (O.Countdown)
                for (var i = 3; i > 0; i--) { Toast.Show($"Recording starts in {i}…", seconds: 1); await Task.Delay(1000); }
            var path = RecordingMath.NewPath(O.FolderOrDefault, DateTime.Now);
            var rec = AppHost.Platform.CreateRecorder();
            rec.Failed += msg => Dispatcher.UIThread.Post(async () => { Toast.Show(msg, error: true, seconds: 8); await StopAsync(); });
            try { await rec.StartAsync(new RecordRequest(rect, path, O, window)); }
            catch (Exception ex)
            {
                rec.Dispose();
                Log.Error("recording start", ex);
                Toast.Show("Couldn't start recording: " + ex.Message, error: true, seconds: 8);
                return false;
            }
            Current = rec; CurrentPath = path;
            LastAudioNote = rec.AudioNote;
            if (rec.AudioNote.Length > 0) Toast.Show("Recording without some sound. " + rec.AudioNote, seconds: 6);
            if (O.ShowIndicator) RecordingIndicator.ShowFor(rect);
            AppHost.Activity.Touch("record");
            Raise();
            return true;
        }
        finally { Starting = false; }
    }

    public static void Pause() { Current?.Pause(); Raise(); }
    public static void Resume() { Current?.Resume(); Raise(); }
    public static void TogglePause() { if (Paused) Resume(); else Pause(); }

    /// <summary>Stops and finishes the file; shows the result (if set to). Returns the file, or null.</summary>
    public static async Task<string?> StopAsync()
    {
        var rec = Current;
        if (rec == null) return null;
        Current = null;
        RecordingIndicator.Current?.Close();
        var path = CurrentPath!;
        var length = rec.Elapsed;
        SKBitmap? thumb = null;
        try
        {
            Toast.Show("Finishing the video…", seconds: 2);
            await rec.StopAsync();
            thumb = rec.LastFrame;
        }
        catch (Exception ex)
        {
            Log.Error("recording stop", ex);
            Toast.Show("The recording couldn't be finished: " + ex.Message, error: true, seconds: 8);
            rec.Dispose();
            Raise();
            return null;
        }
        rec.Dispose();
        LastFile = path;
        Raise();
        if (!File.Exists(path)) { Toast.Show("The recording wasn't saved.", error: true); return null; }
        if (O.ShowPreview) RecordingDoneWindow.Show(path, length, thumb);
        else { thumb?.Dispose(); Toast.Show($"Saved {Path.GetFileName(path)} ({RecordingClock.Format(length)})"); }
        return path;
    }
}

/// <summary>Small always-on-top bar while recording: time, pause/resume, stop. Kept out of the recording on Windows.</summary>
public sealed class RecordingIndicator : Window
{
    public static RecordingIndicator? Current { get; private set; }
    readonly TextBlock _time = new() { FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White, MinWidth = 52 };
    readonly Border _dot = new() { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Brushes.Red, VerticalAlignment = VerticalAlignment.Center };
    readonly Button _pause, _stop;

    public static void ShowFor(PixelRect area)
    {
        Current?.Close();
        var w = new RecordingIndicator();
        Current = w;
        w.Closed += (_, _) => { if (Current == w) Current = null; };
        w.Show();
        // just above the area if there's room, otherwise inside its top edge
        var scale = w.RenderScaling;
        var pw = (int)(w.Bounds.Width * scale);
        var y = area.Y - (int)(44 * scale) >= 0 ? area.Y - (int)(44 * scale) : area.Y + 8;
        w.Position = new PixelPoint(area.X + Math.Max(0, (area.Width - pw) / 2), y);
        try { AppHost.Platform.ExcludeFromCapture(w, true); } catch { }
        w.Refresh();
    }

    RecordingIndicator()
    {
        SystemDecorations = SystemDecorations.None;
        Topmost = true; ShowInTaskbar = false; CanResize = false; ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Title = "Recording";
        _pause = U.IconButton(MaterialIconKind.Pause, "Pause", RecordingService.TogglePause, 16);
        _stop = U.IconButton(MaterialIconKind.Stop, "Stop recording", () => _ = RecordingService.StopAsync(), 16);
        AutomationProperties.SetName(_pause, "Pause recording");
        AutomationProperties.SetName(_stop, "Stop recording");
        foreach (var b in new[] { _pause, _stop }) b.Foreground = Brushes.White;
        Content = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#E6202020")), CornerRadius = new CornerRadius(18), Padding = new Thickness(12, 4),
            Child = U.Row(8, _dot, _time, _pause, _stop),
        };
        U.Live((Control)Content, Refresh);
    }

    public void Refresh()
    {
        var paused = RecordingService.Paused;
        _time.Text = RecordingClock.Format(RecordingService.Elapsed);
        _dot.Background = paused ? Brushes.Orange : Brushes.Red;
        _pause.Content = U.Icon(paused ? MaterialIconKind.Play : MaterialIconKind.Pause, 16);
        ToolTip.SetTip(_pause, paused ? "Resume" : "Pause");
    }
}

/// <summary>A finished recording: play, save a copy, rename, share, show, delete.</summary>
public sealed class RecordingDoneWindow : Window
{
    public static RecordingDoneWindow? Last { get; private set; }
    public string FilePath { get; private set; }
    readonly TextBlock _info = U.Caption("");
    readonly TextBox _name;

    public static RecordingDoneWindow Show(string path, TimeSpan length, SKBitmap? thumb)
    {
        Last?.Close();
        var w = new RecordingDoneWindow(path, length, thumb);
        Last = w;
        w.Closed += (_, _) => { if (Last == w) Last = null; };
        w.Show();
        w.Activate();
        return w;
    }

    RecordingDoneWindow(string path, TimeSpan length, SKBitmap? thumb)
    {
        FilePath = path;
        Title = "Recording - Ledge";
        Icon = App.Bar?.Icon;
        Width = 620; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var img = new Image { MaxHeight = 320, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        if (thumb != null) { img.Source = CaptureService.ToAvalonia(thumb); thumb.Dispose(); }
        _name = U.Input("Name", Path.GetFileNameWithoutExtension(path));
        _name.Width = 320;
        AutomationProperties.SetName(_name, "Recording name");
        Button B(string text, string name, MaterialIconKind icon, Action a, bool accent = false) { var b = U.Btn(text, a, icon, accent); AutomationProperties.SetName(b, name); return b; }
        Button BA(string text, string name, MaterialIconKind icon, Func<Task> a) { var b = U.BtnAsync(text, a, icon); AutomationProperties.SetName(b, name); return b; }
        var buttons = U.Wrap(
            B("Play", "Play", MaterialIconKind.Play, () => AppHost.Platform.Open(FilePath), accent: true),
            BA("Save a copy…", "Save a copy", MaterialIconKind.ContentSaveOutline, SaveCopy),
            BA("Share", "Share", MaterialIconKind.ShareVariantOutline, () => CaptureService.ShareAsync(this, new[] { FilePath }, null, Path.GetFileName(FilePath))),
            B("Show in folder", "Show in folder", MaterialIconKind.FolderOutline, () => AppHost.Platform.ShowInFolder(FilePath)),
            B("Delete", "Delete", MaterialIconKind.DeleteOutline, Delete));
        var rename = B("Rename", "Rename", MaterialIconKind.RenameOutline, () => Rename(_name.Text ?? ""));
        Content = U.Col(10, img, U.Row(8, _name, rename), _info, buttons).Also(c => c.Margin = new Thickness(14));
        _info.Text = $"{RecordingClock.Format(length)} • {StorageUsage.Size(new FileInfo(path).Length)} • {path}" + (RecordingService.LastAudioNote.Length > 0 ? "\n" + RecordingService.LastAudioNote : "");
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    public void Rename(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { Toast.Show("Use a name without \\ / : * ? \" < > |", error: true); return; }
        var target = Path.Combine(Path.GetDirectoryName(FilePath)!, name + ".mp4");
        if (target == FilePath) return;
        if (File.Exists(target)) { Toast.Show("A recording with that name already exists.", error: true); return; }
        try { File.Move(FilePath, target); FilePath = target; Toast.Show("Renamed"); RecordingSill.LastPanel?.Refresh(); }
        catch (Exception ex) { Toast.Show("Couldn't rename: " + ex.Message, error: true); }
    }

    async Task SaveCopy()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = Path.GetFileName(FilePath),
            FileTypeChoices = new[] { new FilePickerFileType("MP4 video") { Patterns = new[] { "*.mp4" } } },
        });
        if (file?.TryGetLocalPath() is not { } p) return;
        File.Copy(FilePath, p, overwrite: true);
        Toast.Show("Saved a copy as " + Path.GetFileName(p));
    }

    public void Delete()
    {
        try { AppHost.Platform.Recycle(FilePath); Toast.Show("Moved to the Recycle Bin"); }
        catch (Exception ex) { Toast.Show("Couldn't delete: " + ex.Message, error: true); return; }
        RecordingSill.LastPanel?.Refresh();
        Close();
    }
}

// =========================================================================== Screen recording tool
public sealed class RecordingSill : Sill
{
    public override string Id => "record";
    public override string Title => "Screen recording";
    public override MaterialIconKind Icon => MaterialIconKind.RecordRec;
    public override string Description => "Record the screen or an area to MP4, with your microphone and the PC's sound";
    public override bool IsLive => RecordingService.Recording;
    public override bool OpensWindows => true;
    public override string? BarText => RecordingService.Recording ? (RecordingService.Paused ? "❚❚ " : "● ") + RecordingClock.Format(RecordingService.Elapsed) : null;

    public static RecordingPanel? LastPanel { get; private set; }
    public override Control CreatePanel() => LastPanel = new RecordingPanel();

    public sealed class RecordingPanel : StackPanel
    {
        static RecordingOptions O => AppHost.Settings.Recording;
        readonly StackPanel _idle, _live;
        readonly TextBlock _time = new() { FontSize = 36, FontWeight = FontWeight.Light, HorizontalAlignment = HorizontalAlignment.Center };
        readonly TextBlock _state = new() { HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.8 };
        readonly Button _pause;
        readonly StackPanel _files = new() { Spacing = 4 };
        readonly TextBlock _note = U.Caption("");
        int _fileCount = -1;

        public RecordingPanel()
        {
            Spacing = 8;
            Button Big(string text, string name, MaterialIconKind icon, CaptureKind kind, bool accent)
            {
                var b = U.BtnAsync(text, async () => { await RecordingService.StartAsync(kind); }, icon, accent);
                AutomationProperties.SetName(b, name);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                return b;
            }
            var grid = new UniformGrid { Columns = 2 };
            grid.Children.Add(Big("Record area", "Record area", MaterialIconKind.SelectDrag, CaptureKind.Area, true).Also(b => b.Margin = new Thickness(0, 0, 4, 0)));
            grid.Children.Add(Big("Full screen", "Record full screen", MaterialIconKind.Monitor, CaptureKind.FullScreen, false).Also(b => b.Margin = new Thickness(4, 0, 0, 0)));
            grid.Children.Add(Big("Window", "Record window", MaterialIconKind.WindowMaximize, CaptureKind.Window, false).Also(b => { b.Margin = new Thickness(0, 4, 4, 0); ToolTip.SetTip(b, "Records only that window, even while you work in other windows in front of it (not while it's minimized)."); }));
            grid.Children.Add(Big("Choose screen", "Record one screen", MaterialIconKind.MonitorScreenshot, CaptureKind.Monitor, false).Also(b => b.Margin = new Thickness(4, 4, 0, 0)));
            ToggleSwitch Sw(string label, bool value, Action<bool> set)
            {
                var t = new ToggleSwitch { IsChecked = value, OnContent = "", OffContent = "" };
                AutomationProperties.SetName(t, label);
                t.IsCheckedChanged += (_, _) => U.Safe(() => { set(t.IsChecked == true); AppHost.Settings.Save(); });
                var row = new DockPanel();
                DockPanel.SetDock(t, Avalonia.Controls.Dock.Right);
                row.Children.Add(t); row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
                return t.Also(_ => _rows.Add(row));
            }
            Sw("Microphone", O.Microphone, v => O.Microphone = v);
            Sw("Device audio", O.DeviceAudio, v => O.DeviceAudio = v);
            Sw("Show the mouse pointer", O.ShowCursor, v => O.ShowCursor = v);
            _idle = U.Col(8, grid);
            foreach (var r in _rows) _idle.Children.Add(r);
            _idle.Children.Add(U.Caption($"MP4 (H.264{(O.Microphone || O.DeviceAudio ? " + AAC sound" : "")}) • {O.Fps} fps • {O.Quality} quality • {O.Resolution switch { RecordResolution.P1080 => "up to 1080p", RecordResolution.P720 => "up to 720p", RecordResolution.P480 => "up to 480p", _ => "original size" }} • saved in {O.FolderOrDefault}"));

            _pause = U.Btn("Pause", RecordingService.TogglePause, MaterialIconKind.Pause);
            AutomationProperties.SetName(_pause, "Pause recording");
            var stop = U.BtnAsync("Stop", async () => { await RecordingService.StopAsync(); }, MaterialIconKind.Stop, accent: true);
            AutomationProperties.SetName(stop, "Stop recording");
            _live = U.Col(8, U.Card(U.Col(4, _time, _state)), U.Row(8, _pause, stop).Also(r => r.HorizontalAlignment = HorizontalAlignment.Center), _note);

            Children.Add(_idle);
            Children.Add(_live);
            Children.Add(U.Separator());
            Children.Add(new TextBlock { Text = "Recordings", FontWeight = FontWeight.SemiBold });
            Children.Add(_files);
            Children.Add(U.Row(6,
                U.Btn("Open folder", () => { Directory.CreateDirectory(O.FolderOrDefault); AppHost.Platform.Open(O.FolderOrDefault); }, MaterialIconKind.FolderOpenOutline),
                U.Btn("Settings", () => SettingsWindow.ShowPage("record"), MaterialIconKind.CogOutline)));
            U.Live(this, Refresh);
            Refresh();
        }

        readonly List<Control> _rows = new();

        public void Refresh()
        {
            var rec = RecordingService.Recording;
            _idle.IsVisible = !rec;
            _live.IsVisible = rec;
            if (rec)
            {
                _time.Text = RecordingClock.Format(RecordingService.Elapsed);
                _state.Text = RecordingService.Paused ? "Paused" : "Recording";
                _pause.Content = U.Row(4, U.Icon(RecordingService.Paused ? MaterialIconKind.Play : MaterialIconKind.Pause, 16), new TextBlock { Text = RecordingService.Paused ? "Resume" : "Pause" });
                _note.Text = RecordingService.LastAudioNote;
            }
            var files = RecordingMath.List(O.FolderOrDefault);
            if (files.Count != _fileCount || files.FirstOrDefault()?.Path != (_files.Tag as string)) RenderFiles(files);
        }

        void RenderFiles(List<RecordingFile> files)
        {
            _fileCount = files.Count;
            _files.Tag = files.FirstOrDefault()?.Path;
            _files.Children.Clear();
            if (files.Count == 0) { _files.Children.Add(U.Caption("Your recordings appear here.")); return; }
            foreach (var f in files.Take(6))
            {
                var path = f.Path;
                var name = new TextBlock { Text = Path.GetFileNameWithoutExtension(path), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                var info = U.Caption($"{f.Time:ddd HH:mm} • {StorageUsage.Size(f.Bytes)}");
                var play = U.IconButton(MaterialIconKind.Play, "Play", () => AppHost.Platform.Open(path), 14);
                var share = U.IconButton(MaterialIconKind.ShareVariantOutline, "Share", () => { if (TopLevel.GetTopLevel(this) is { } tl) _ = CaptureService.ShareAsync(tl, new[] { path }, null, Path.GetFileName(path)); }, 14);
                var show = U.IconButton(MaterialIconKind.FolderOutline, "Show in folder", () => AppHost.Platform.ShowInFolder(path), 14);
                var del = U.IconButton(MaterialIconKind.DeleteOutline, "Delete", () => { AppHost.Platform.Recycle(path); Toast.Show("Moved to the Recycle Bin"); _fileCount = -1; Refresh(); }, 14);
                AutomationProperties.SetName(del, "Delete recording " + Path.GetFileName(path));
                AutomationProperties.SetName(play, "Play recording " + Path.GetFileName(path));
                var row = new DockPanel();
                var btns = U.Row(0, play, share, show, del);
                DockPanel.SetDock(btns, Avalonia.Controls.Dock.Right);
                row.Children.Add(btns); row.Children.Add(U.Col(0, name, info));
                _files.Children.Add(row);
            }
            if (files.Count > 6) _files.Children.Add(U.Caption($"+ {files.Count - 6} more in the folder"));
        }
    }
}
