namespace Ledge.App.Platform;

/// <summary>Alarm sounds (Windows' media player, any format Windows plays) and vibration (game controllers' rumble:
/// Windows PCs and laptops have no vibration motor of their own).</summary>
public sealed partial class WindowsPlatform
{
#if WINDOWS
    sealed class Playing : IDisposable
    {
        readonly Windows.Media.Playback.MediaPlayer _p;
        public Playing(Windows.Media.Playback.MediaPlayer p) { _p = p; }
        public void Dispose() { try { _p.Pause(); _p.Dispose(); } catch { } }
    }

    public IDisposable? PlaySound(string file, int volume, bool loop)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var p = new Windows.Media.Playback.MediaPlayer
            {
                Source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(file)),
                IsLoopingEnabled = loop,
                Volume = Math.Clamp(volume, 0, 100) / 100.0,
                AudioCategory = Windows.Media.Playback.MediaPlayerAudioCategory.Alerts,
            };
            p.CommandManager.IsEnabled = false;   // not shown in the media flyout as "now playing"
            p.Play();
            return new Playing(p);
        }
        catch (Exception ex) { Log.Error("alarm sound", ex); return null; }
    }

    public string Vibrate(int milliseconds)
    {
        try
        {
            var pads = Windows.Gaming.Input.Gamepad.Gamepads.ToList();
            if (pads.Count == 0) return "No vibration device is connected. Windows PCs vibrate only through a connected game controller.";
            foreach (var g in pads) g.Vibration = new Windows.Gaming.Input.GamepadVibration { LeftMotor = 0.8, RightMotor = 0.8 };
            _ = Task.Delay(Math.Clamp(milliseconds, 50, 5000)).ContinueWith(_ => { foreach (var g in pads) try { g.Vibration = default; } catch { } });
            return $"Vibrating {pads.Count} game controller{(pads.Count == 1 ? "" : "s")}.";
        }
        catch (Exception ex) { Log.Error("vibrate", ex); return "Vibration isn't available: " + ex.Message; }
    }
#else
    public IDisposable? PlaySound(string file, int volume, bool loop) => null;
    public string Vibrate(int milliseconds) => "Vibration needs the Windows build.";
#endif
}
