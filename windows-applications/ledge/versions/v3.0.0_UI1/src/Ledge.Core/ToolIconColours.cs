namespace Ledge.Core;

/// <summary>
/// 3.0.0_UI1: colours for "Colourful" tool icons (Settings › Appearance › Tool icons). Ledge's own tools have one here;
/// another extension gets one only when its extension.json gives "iconColor" for the tool. A tool without a colour
/// keeps its normal icon.
/// </summary>
public static class ToolIconColours
{
    static readonly Dictionary<string, string> Own = new(StringComparer.OrdinalIgnoreCase)
    {
        ["clipboard"] = "#0F6CBD", ["deck"] = "#038387", ["launcher"] = "#8764B8", ["commands"] = "#69797E",
        ["media"] = "#E3008C", ["meeting"] = "#5B5FC7", ["meetings"] = "#5B5FC7", ["calendar"] = "#D83B01",
        ["reminder"] = "#F7630C", ["pomodoro"] = "#D13438", ["awake"] = "#C19C00", ["perf"] = "#10893E",
        ["units"] = "#0099BC", ["currency"] = "#498205", ["wallet"] = "#107C10", ["notes"] = "#EAA300",
        ["url"] = "#0078D4", ["browser"] = "#0099BC", ["downloads"] = "#0063B1", ["devtools"] = "#4F6BED",
        ["text"] = "#637CEF", ["selection"] = "#8E8CD8", ["finder"] = "#CA5010", ["files"] = "#CA5010",
        ["color"] = "#C239B3", ["ruler"] = "#7A7574", ["image"] = "#E74856", ["screenshot"] = "#0063B1",
        ["record"] = "#E81123", ["ocr"] = "#6B69D6",
    };

    /// <summary>The colour for a tool: the extension's own "iconColor" first, then Ledge's own tools, else null.</summary>
    public static string? For(string toolId, string? declared = null, bool ownTool = true)
    {
        if (IsHex(declared)) return declared;
        if (!ownTool) return null;
        return Own.TryGetValue(toolId, out var c) ? c : null;
    }

    static bool IsHex(string? s) => s is { Length: 7 } && s[0] == '#' && s.Skip(1).All(Uri.IsHexDigit);
}
