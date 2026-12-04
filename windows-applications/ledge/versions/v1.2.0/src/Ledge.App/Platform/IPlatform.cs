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

/// <summary>Everything Ledge needs from the operating system. WindowsPlatform is the real one; FallbackPlatform keeps the UI runnable elsewhere.</summary>
public interface IPlatform
{
    string Name { get; }

    /// <summary>Docks the bar on the given screen edge; returns the rectangle used, in physical pixels.</summary>
    PixelRect DockBar(Window bar, LedgeSettings settings, Screen screen);
    void UndockBar(Window bar);
    bool IsBarRegistered { get; }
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
    Task SetClipboardTextAsync(string text);
    Task SetClipboardImageAsync(byte[] png);

    /// <summary>Last foreground window that isn't Ledge, and its process exe name.</summary>
    string? LastForegroundProcess { get; }
    void SendKeysToLastApp(KeyChord chord);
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
    void OpenWith(string exe, string argument);
    void ShowInFolder(string path);
    byte[]? FileIconPng(string path);

    string Protect(string secret);
    string Unprotect(string data);
}
