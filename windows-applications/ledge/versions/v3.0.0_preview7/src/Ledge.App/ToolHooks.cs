using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Ledge.App.Ui;
using Ledge.Core;

namespace Ledge.App;

/// <summary>
/// The few places where Ledge itself talks to a tool (2.9). Tools are extensions now, so Ledge can't name their classes:
/// it raises these events or calls these helpers, and the tool's extension listens.
/// </summary>
public static class ToolHooks
{
    /// <summary>Ask the Launcher to open a Tab Group for editing (from the Maximum view's tab menu).</summary>
    public static event Action<string>? EditTabGroupRequested;
    public static string? PendingEditTabGroup { get; set; }
    public static void RequestEditTabGroup(string id) { PendingEditTabGroup = id; EditTabGroupRequested?.Invoke(id); }

    /// <summary>A screenshot was saved or deleted: the Screenshot panel refreshes its gallery.</summary>
    public static event Action? ScreenshotsChanged;
    public static void RaiseScreenshotsChanged() => ScreenshotsChanged?.Invoke();

    /// <summary>"Open all" for an App Group (set by the Launcher extension; 0 when it isn't installed).</summary>
    public static Func<LaunchGroup, int>? OpenGroup { get; set; }
    /// <summary>Opens one Launcher item (missing items show the "can't open" window), the window open now, and its Find it again (2.9.0_UI1; set by the Launcher).</summary>
    public static Action<LaunchItem>? LaunchItem { get; set; }
    public static Func<Avalonia.Controls.Window?> MissingWindow { get; set; } = () => null;
    public static Action<string>? RelinkMissing { get; set; }

    /// <summary>The screen ruler (set by its extension), for the ruler's settings page.</summary>
    public static Func<bool> RulerOpen { get; set; } = () => false;
    public static Action RulerToggle { get; set; } = () => { };
    public static Action RulerRelayout { get; set; } = () => { };
    public static Func<(double PxPerMm, string Source)> RulerScale { get; set; } = () => (96 / 25.4, "Windows display scale");

    public static async Task<IReadOnlyList<string>> PickFiles(IReadOnlyList<FilePickerFileType>? types = null, bool multiple = true)
    {
        var sp = App.Bar?.StorageProvider;
        if (sp == null) return Array.Empty<string>();
        var files = await BarWindow.HoldPopup(() => sp.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = multiple, FileTypeFilter = types }));
        return files.Select(f => f.TryGetLocalPath()).Where(p => p != null).Cast<string>().ToList();
    }

    public static async Task<string?> PickFolder()
    {
        var sp = App.Bar?.StorageProvider;
        if (sp == null) return null;
        var r = await BarWindow.HoldPopup(() => sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false }));
        return r.FirstOrDefault()?.TryGetLocalPath();
    }
}
