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

    static void Raise() => Dispatcher.UIThread.Post(() => { Changed?.Invoke(); RecordingIndicator.Current?.Refresh(); });
    public static void NotifyChanged() => Raise();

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
    readonly TextBlock _time = new() { FontSize = Ty.X(14), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White, MinWidth = 52 };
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
    /// <summary>3.0: set by the Screen recording extension (1.1.0+): opens its editor for a recording. Null = no Edit button.</summary>
    public static Action<string>? EditHandler { get; set; }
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
            B("Edit", "Edit", MaterialIconKind.ContentCut, () => EditHandler?.Invoke(FilePath)).Also(b => b.IsVisible = EditHandler != null),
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
        try { File.Move(FilePath, target); FilePath = target; Toast.Show("Renamed"); RecordingService.NotifyChanged(); }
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
        RecordingService.NotifyChanged();
        Close();
    }
}
