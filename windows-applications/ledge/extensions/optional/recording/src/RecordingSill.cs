using Ledge.App;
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
    // 1.1.0: "Edit" in the window after a recording opens the editor (trim, capture frame)
    public RecordingSill() { RecordingDoneWindow.EditHandler = path => RecordingEditorWindow.Open(path); }
    static RecordingSill() => RecordingService.Changed += () => LastPanel?.Refresh();
    public override Control CreatePanel() => LastPanel = new RecordingPanel();

    public sealed class RecordingPanel : StackPanel
    {
        static RecordingOptions O => AppHost.Settings.Recording;
        readonly StackPanel _idle, _live;
        readonly TextBlock _time = new() { FontSize = Ty.X(36), FontWeight = FontWeight.Light, HorizontalAlignment = HorizontalAlignment.Center };
        readonly TextBlock _state = new() { HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.8 };
        readonly Button _pause;
        readonly StackPanel _files = new() { Spacing = 4 };
        readonly TextBlock _note = U.Caption("");
        int _fileCount = -1;

        public RecordingPanel()
        {
            Spacing = Look.Gap;
            // UI1: what to record as icon tiles (one click starts)
            var modes = new (MaterialIconKind Icon, string Title, string Sub, string Name, CaptureKind Kind)[]
            {
                (MaterialIconKind.SelectDrag, "Area", "Drag a box", "Record area", CaptureKind.Area),
                (MaterialIconKind.WindowMaximize, "Window", "Even behind others", "Record window", CaptureKind.Window),
                (MaterialIconKind.Monitor, "Full screen", "All screens", "Record full screen", CaptureKind.FullScreen),
                (MaterialIconKind.MonitorScreenshot, "Screen", "Pick one", "Record one screen", CaptureKind.Monitor),
            };
            var grid = Kit.Tiles(modes.Select(m => (m.Icon, m.Title, m.Sub)), 0, i => U.Safe(() => _ = Start(modes[i].Kind, modes[i].Name)), columns: 4);
            for (var i = 0; i < modes.Length; i++) AutomationProperties.SetName(grid.Buttons[i], modes[i].Name);
            ToolTip.SetTip(grid.Buttons[1], "Records only that window, even while you work in other windows in front of it (not while it's minimized).");
            static async Task Start(CaptureKind k, string name)
            {
                try { await RecordingService.StartAsync(k); }
                catch (Exception ex) { Toast.Show(ex.Message, error: true); Log.Error(name, ex); }
            }
            ToggleSwitch Sw(string label, bool value, Action<bool> set)
            {
                var t = new ToggleSwitch { IsChecked = value, OnContent = "", OffContent = "" };
                AutomationProperties.SetName(t, label);
                t.IsCheckedChanged += (_, _) => U.Safe(() => { set(t.IsChecked == true); AppHost.Settings.Save(); });
                t.MinWidth = 0;
                return t;
            }
            _rows.Add(Kit.Row(MaterialIconKind.Microphone, "Microphone", null, Sw("Microphone", O.Microphone, v => O.Microphone = v)));
            _rows.Add(Kit.Row(MaterialIconKind.VolumeHigh, "Device audio", "Sound playing on this PC", Sw("Device audio", O.DeviceAudio, v => O.DeviceAudio = v)));
            _rows.Add(Kit.Row(MaterialIconKind.CursorDefaultOutline, "Mouse pointer", null, Sw("Show the mouse pointer", O.ShowCursor, v => O.ShowCursor = v)));
            _idle = U.Col(Look.Gap, Kit.Section("Record", grid), Kit.Group(U.Col(4, _rows.ToArray())));
            _idle.Children.Add(Kit.Secondary($"MP4 (H.264{(O.Microphone || O.DeviceAudio ? " + AAC sound" : "")}) • {O.Fps} fps • {O.Quality} quality • {O.Resolution switch { RecordResolution.P1080 => "up to 1080p", RecordResolution.P720 => "up to 720p", RecordResolution.P480 => "up to 480p", _ => "original size" }} • saved in {O.FolderOrDefault}"));

            _pause = U.Btn("Pause", RecordingService.TogglePause, MaterialIconKind.Pause);
            AutomationProperties.SetName(_pause, "Pause recording");
            var stop = U.BtnAsync("Stop", async () => { await RecordingService.StopAsync(); }, MaterialIconKind.Stop, accent: true);
            AutomationProperties.SetName(stop, "Stop recording");
            _live = U.Col(Look.Gap, Kit.Group(U.Col(4, _time, _state), new Thickness(12, 16)), U.Row(8, _pause, stop).Also(r => r.HorizontalAlignment = HorizontalAlignment.Center), _note);

            Children.Add(_idle);
            Children.Add(_live);
            var folder = U.IconButton(MaterialIconKind.FolderOpenOutline, "Open folder", () => { Directory.CreateDirectory(O.FolderOrDefault); AppHost.Platform.Open(O.FolderOrDefault); }, 15);
            Children.Add(new DockPanel { Children = { folder.Also(c => DockPanel.SetDock(c, Avalonia.Controls.Dock.Right)), Kit.Label("Recordings").Also(l => l.VerticalAlignment = VerticalAlignment.Center) } });
            Children.Add(_files);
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
            if (files.Count == 0) { _files.Children.Add(Kit.Empty(MaterialIconKind.RecordRec, "No recordings yet", "Pick what to record above. Your videos appear here.")); return; }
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
                _files.Children.Add(U.Card(row).Also(c => c.Padding = new Thickness(10, 6, 4, 6)));
            }
            if (files.Count > 6) _files.Children.Add(U.Caption($"+ {files.Count - 6} more in the folder"));
        }
    }
}
