using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Ledge.Core;

namespace Ledge.App.Platform;

public enum MediaAction { PlayPause, Next, Previous }

public sealed class MediaInfo
{
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string AppId { get; init; } = "";
    public bool IsPlaying { get; init; }
    public byte[]? Thumbnail { get; init; }
}

public sealed record PerfSample(double? Cpu, double RamPercent, ulong RamUsed, ulong RamTotal, double? Gpu);

public sealed record InstalledBrowser(string Name, string Path);

/// <summary>A visible top-level window of another app: handle, title, process name and frame on screen (physical px).</summary>
public sealed record WindowInfo(IntPtr Handle, string Title, string Process, PixelRect Bounds);

/// <summary>Everything Ledge needs from the operating system. WindowsPlatform is the real one; FallbackPlatform keeps the UI runnable elsewhere.</summary>
/// <summary>A permission Ledge relies on: its state and where to change it (an ms-settings: link), if anywhere.</summary>
public sealed record PermissionInfo(string Name, string Status, string Detail, string? SettingsUri);

public interface IPlatform
{
    string Name { get; }

    /// <summary>Docks the bar on the given screen edge; returns the rectangle used, in physical pixels.</summary>
    PixelRect DockBar(Window bar, LedgeSettings settings, Screen screen);
    void UndockBar(Window bar);
    bool IsBarRegistered { get; }
    /// <summary>"Reserve Screen Window": keeps a full-height strip at the left or right of the screen for the Maximum view (like the
    /// taskbar), so maximized windows don't cover it. Returns the strip in physical pixels.</summary>
    PixelRect ReserveSide(Window w, Screen screen, bool right, int widthPx);
    void ReleaseSide(Window w);
    /// <summary>The work area of the monitor the window is on, read now from the system (Avalonia's Screen objects are
    /// snapshots and can still show the reduced area right after a reserved strip is released).</summary>
    PixelRect WorkArea(Window w, Screen screen);
    /// <summary>Moves and sizes a window in physical pixels without changing its z-order or focus.</summary>
    void PlaceWindow(Window w, PixelRect r);
    bool IsSideReserved { get; }
    void HideFromTaskSwitcher(Window w);
    void ExcludeFromCapture(TopLevel w, bool exclude);

    bool RegisterHotkey(int id, string hotkey, Action callback);
    void UnregisterHotkey(int id);

    /// <summary>Raised on the UI thread when something new is copied.</summary>
    event Action<ClipItem, byte[]?>? Copied;
    void StartClipboardWatch();
    Task SetClipboardAsync(ClipItem item, string imageDir);
    /// <summary>Puts the item on the clipboard, returns focus to the app used before Ledge, and presses Ctrl+V.</summary>
    Task PasteAsync(ClipItem item, string imageDir);
    Task<string?> GetClipboardTextAsync();
    /// <summary>Puts text on the clipboard. <paramref name="addToHistory"/>: a user's Copy in a Ledge tool, which
    /// clipboard history records like any other copy. Leave it false when Ledge only restores or pastes something.</summary>
    Task SetClipboardTextAsync(string text, bool addToHistory = false);
    Task SetClipboardImageAsync(byte[] png, bool addToHistory = false);
    /// <summary>The picture on the clipboard as PNG (PNG or bitmap formats), or null.</summary>
    Task<byte[]?> GetClipboardImageAsync();
    /// <summary>Files copied in Explorer (paths), or empty.</summary>
    Task<IReadOnlyList<string>> GetClipboardFilesAsync();

    /// <summary>Last foreground window that isn't Ledge, and its process exe name.</summary>
    string? LastForegroundProcess { get; }
    void SendKeysToLastApp(KeyChord chord);
    /// <summary>Copy Deck paste: remembers the last app as the paste target and brings it to the front. False if there is none.</summary>
    bool FocusPasteTarget();
    /// <summary>True while the window chosen by <see cref="FocusPasteTarget"/> is still the foreground window.</summary>
    bool PasteTargetInFront();
    /// <summary>Sends a key chord to whatever has focus, immediately.</summary>
    void SendChordNow(KeyChord chord);
    /// <summary>Waits until Ctrl, Alt, Shift and Win are released (so a held shortcut doesn't mix with the keys Ledge sends). False on timeout.</summary>
    Task<bool> WaitForModifiersReleasedAsync(int timeoutMs);
    void PollForeground();

    Task<MediaInfo?> GetMediaAsync();
    Task MediaAsync(MediaAction action);

    PerfSample SamplePerf();
    Rgba? PixelAtCursor();
    PixelPoint CursorPosition();

    void SetAutoStart(bool enabled);
    bool GetAutoStart();
    IReadOnlyList<InstalledBrowser> InstalledBrowsers();
    void Open(string target, string arguments = "", bool asAdmin = false);
    /// <summary>Brings an already running copy of the app at <paramref name="exePath"/> to the front. False if none is running.</summary>
    bool FocusRunning(string exePath);
    void OpenWith(string exe, string argument);
    void ShowInFolder(string path);
    byte[]? FileIconPng(string path);

    string Protect(string secret);
    string Unprotect(string data);

    /// <summary>Keeps the PC (and optionally the display) awake until called again with false (Keep Awake).</summary>
    void SetKeepAwake(bool system, bool display);
    /// <summary>Battery / mains state, or null when it can't be read.</summary>
    PowerState? GetPowerState();
    /// <summary>Pixels per millimetre from the monitor's reported physical size at a screen point, or null.</summary>
    double? MonitorPxPerMm(int x, int y);
    /// <summary>Clips a window to a polygon (window-relative physical px) so only that part takes clicks; null restores the full rectangle.</summary>
    void SetWindowShape(Window w, PixelPoint[]? polygon);

    /// <summary>Pixels of a screen rectangle (physical px, virtual-screen coordinates), or null.</summary>
    SkiaSharp.SKBitmap? CaptureScreen(PixelRect r);
    /// <summary>OCR languages available on this PC.</summary>
    IReadOnlyList<OcrLanguage> OcrLanguages();
    Task<OcrOutcome> RecognizeAsync(SkiaSharp.SKBitmap bmp, string language);
    /// <summary>Opens the system share sheet for files and/or text. False if there is none.</summary>
    bool Share(TopLevel owner, IReadOnlyList<string> files, string? text, string title);
    /// <summary>Moves a file or folder to the Recycle Bin (deletes it where there is none).</summary>
    void Recycle(string path);
    IReadOnlyList<PermissionInfo> Permissions();
    /// <summary>Visible windows of other apps, front-most first (Ledge's own windows left out).</summary>
    IReadOnlyList<WindowInfo> VisibleWindows();
    /// <summary>Where the window is now (physical px), or null when it's closed or minimized.</summary>
    PixelRect? WindowBounds(IntPtr handle);
    /// <summary>The window's own pixels, even where other windows cover it (Windows: PrintWindow). Null when minimized or closed.</summary>
    SkiaSharp.SKBitmap? CaptureWindow(IntPtr handle);
    /// <summary>Plays a sound file (WAV, MP3, WMA, M4A…) at a volume 0–100, looping if asked. Dispose stops it. Null if it can't play.</summary>
    IDisposable? PlaySound(string file, int volume, bool loop);
    /// <summary>Vibrates what can vibrate (on Windows PCs: connected game controllers). Returns what happened, in words.</summary>
    string Vibrate(int milliseconds);

    /// <summary>Seconds since the last keyboard or mouse input anywhere (0 when unknown).</summary>
    double IdleSeconds();
    /// <summary>Windows locked, user signing out, or the PC going to sleep.</summary>
    event Action? SessionLocked;
    /// <summary>Copies a secret: not recorded in Ledge's history, kept out of Windows clipboard history and cloud clipboard,
    /// and cleared after <paramref name="clearAfterSeconds"/> if it is still what's on the clipboard.</summary>
    Task SetSecretTextAsync(string text, int clearAfterSeconds);
    /// <summary>A new screen recorder (Windows: GDI + WASAPI + Windows' H.264 encoder).</summary>
    IScreenRecorder CreateRecorder();
}
