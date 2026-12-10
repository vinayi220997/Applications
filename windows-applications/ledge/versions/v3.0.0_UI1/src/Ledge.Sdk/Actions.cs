namespace Ledge.Sdk;

/// <summary>
/// 3.0 (A5): a named action that a tool offers to the rest of Ledge and to the browser companion, such as
/// "image.edit", "clipboard.add" or "link.qr". Ids are "area.verb", lower case.
/// </summary>
/// <param name="Accepts">What the action takes: "text", "url", "image", "file" or "none".</param>
public sealed record LedgeAction(string Id, string Title, string Accepts = "text");

/// <summary>What an action works on. Only the fields that apply are set.</summary>
public sealed class ActionInput
{
    public string? Text { get; init; }
    public string? Url { get; init; }
    /// <summary>A local file (an image or document), for "image" and "file" actions.</summary>
    public string? FilePath { get; init; }
    /// <summary>The page the input came from, when it came from the browser.</summary>
    public string? PageUrl { get; init; }
    public string? PageTitle { get; init; }
    /// <summary>Extra named values (e.g. "group" for a Launcher group name, "urls" for several tabs, one per line).</summary>
    public IReadOnlyDictionary<string, string> Extra { get; init; } = new Dictionary<string, string>();
}

/// <summary>The result of an action: a short message for the person and optional text (e.g. a converted value).</summary>
public sealed record ActionResult(bool Ok, string Message = "", string? Text = null)
{
    public static ActionResult Done(string message = "", string? text = null) => new(true, message, text);
    public static ActionResult Fail(string message) => new(false, message);
}

/// <summary>Offered through <see cref="IExtensionContext.GetService{T}"/>: register, list and run actions.</summary>
public interface IActionBus
{
    /// <summary>Offers an action until the extension stops. A later registration of the same id replaces it.</summary>
    void Register(LedgeAction action, Func<ActionInput, Task<ActionResult>> run);
    IReadOnlyList<LedgeAction> Actions { get; }
    /// <summary>Runs an action on the UI thread. Unknown id → a failed result, never an exception.</summary>
    Task<ActionResult> RunAsync(string id, ActionInput input);
}
