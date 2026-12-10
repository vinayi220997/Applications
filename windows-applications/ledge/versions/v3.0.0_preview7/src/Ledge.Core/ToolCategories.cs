namespace Ledge.Core;

/// <summary>
/// 3.0 (M1–M9, widgets): related tools are one category. Each tool stays a widget you can pin to any space of any
/// profile; its panel opens as a tab of the category panel, next to the category's other widgets. Data stays with each
/// tool, so nothing moves on disk.
/// </summary>
public sealed record ToolCategory(string Id, string Title, string Icon, IReadOnlyList<string> Tools, string Code);

public static class ToolCategories
{
    public static readonly IReadOnlyList<ToolCategory> All = new ToolCategory[]
    {
        new("converter", "Converter", "SwapHorizontal", new[] { "units", "currency" }, "M1"),
        new("meetings", "Meetings", "Video", new[] { "meeting", "meetings" }, "M2"),
        new("text", "Text tools", "FormatText", new[] { "selection", "text", "finder" }, "M3"),
        new("capture", "Capture", "Camera", new[] { "screenshot", "record", "ocr" }, "M4"),
        new("clipboard", "Clipboard", "ClipboardTextMultipleOutline", new[] { "clipboard", "deck" }, "M5"),
        new("focus", "Focus & reminders", "BellOutline", new[] { "reminder", "pomodoro" }, "M6"),
        new("browser", "Browser", "Web", new[] { "browser", "url" }, "M7"),
        new("measure", "Measure & pick", "Ruler", new[] { "color", "ruler" }, "M8"),
        new("launcher", "Launcher", "RocketLaunchOutline", new[] { "launcher", "commands" }, "M9"),
    };

    /// <summary>The category a tool belongs to, or null for a tool on its own.</summary>
    public static ToolCategory? Of(string toolId) => All.FirstOrDefault(c => c.Tools.Contains(toolId));

    /// <summary>Short tab names inside the category panel.</summary>
    public static string TabTitle(string toolId, string fallback) => toolId switch
    {
        "units" => "Units", "currency" => "Currency",
        "meeting" => "In a call", "meetings" => "Upcoming",
        "selection" => "Selected text", "text" => "Transform", "finder" => "Find",
        "screenshot" => "Screenshot", "record" => "Record", "ocr" => "Screen text",
        "clipboard" => "History", "deck" => "Collect & paste",
        "reminder" => "Reminders", "pomodoro" => "Focus timer",
        "browser" => "Zoom", "url" => "Links",
        "color" => "Colour", "ruler" => "Ruler",
        "launcher" => "Groups", "commands" => "Commands",
        _ => fallback,
    };
}
