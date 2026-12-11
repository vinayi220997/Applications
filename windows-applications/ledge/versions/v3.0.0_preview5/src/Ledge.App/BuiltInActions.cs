using Ledge.Core;
using Ledge.Sdk;

namespace Ledge.App;

/// <summary>
/// 3.0 (A5): the actions Ledge's own tools offer through <see cref="ActionBus"/>. Each one is there only while its tool's
/// extension is turned on, so the browser companion never runs a tool the person turned off.
/// </summary>
public static class BuiltInActions
{
    sealed record Def(string Tool, LedgeAction Action, Func<ActionInput, Task<ActionResult>> Run);

    static string Input(ActionInput i) => (i.Text ?? i.Url ?? i.PageUrl ?? "").Trim();

    static readonly Def[] All =
    {
        new("clipboard", new("clipboard.add", "Add to clipboard history", "text"), i =>
        {
            var t = Input(i);
            if (t.Length == 0) return Task.FromResult(ActionResult.Fail("There was nothing to add."));
            AppHost.Clipboard.Add(ClipClassifier.FromText(t));
            return Task.FromResult(ActionResult.Done("Added to clipboard history."));
        }),
        new("url", new("link.clean", "Copy clean link (no tracking)", "url"), async i =>
        {
            var t = Input(i);
            if (t.Length == 0) return ActionResult.Fail("There was no link.");
            var clean = LinkCleaner.Clean(t);
            await AppHost.Platform.SetClipboardTextAsync(clean, addToHistory: true);
            return ActionResult.Done(clean == t ? "Copied (it had nothing to remove)." : "Copied the clean link.", clean);
        }),
        new("url", new("link.shorten", "Copy short link", "url"), async i =>
        {
            var t = Input(i);
            if (t.Length == 0) return ActionResult.Fail("There was no link.");
            var s = await AppHost.Shortener.ShortenAsync(t);
            await AppHost.Platform.SetClipboardTextAsync(s, addToHistory: true);
            return ActionResult.Done("Copied the short link.", s);
        }),
        new("reminder", new("reminder.add", "Remind me", "text"), i =>
        {
            var t = Input(i);
            if (i.PageTitle is { Length: > 0 } title && t == (i.PageUrl ?? "").Trim()) t = title + " – " + t;
            if (t.Length == 0) return Task.FromResult(ActionResult.Fail("There was nothing to remind you about."));
            var min = i.Extra.TryGetValue("minutes", out var m) && int.TryParse(m, out var n)
                ? Math.Clamp(n, ReminderService.MinMinutes, ReminderService.MaxMinutes) : ReminderService.DefaultMinutes;
            AppHost.Reminders.Add(t.Length > 200 ? t[..200] : t, min);
            return Task.FromResult(ActionResult.Done($"Reminder set for {min} minutes."));
        }),
        new("launcher", new("launcher.add-group", "Save tabs as a Launcher group", "url"), i =>
        {
            var urls = (i.Extra.TryGetValue("urls", out var list) ? list : Input(i))
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(u => Uri.TryCreate(u, UriKind.Absolute, out var x) && (x.Scheme == "http" || x.Scheme == "https"))
                .Distinct().Take(50).ToList();
            if (urls.Count == 0) return Task.FromResult(ActionResult.Fail("There were no web pages to save."));
            var name = i.Extra.TryGetValue("group", out var g) && !string.IsNullOrWhiteSpace(g) ? g.Trim() : "Tabs " + DateTime.Now.ToString("d MMM HH:mm");
            var group = AppHost.Launcher.AddGroup(name);
            foreach (var u in urls) AppHost.Launcher.AddItem(group, u);
            return Task.FromResult(ActionResult.Done($"Saved {urls.Count} page{(urls.Count == 1 ? "" : "s")} as \"{group.Name}\" in Launcher."));
        }),
    };

    static bool _hooked;

    /// <summary>Registers the actions of the tools that are on, and keeps that true as extensions turn on and off.</summary>
    public static void Start()
    {
        Sync();
        if (_hooked) return;
        _hooked = true;
        Extensions.ExtensionManager.Changed += Sync;
    }

    public static void Sync()
    {
        foreach (var d in All)
        {
            var owner = "builtin:" + d.Tool;
            if (Extensions.ExtensionManager.IsToolOn(d.Tool)) ActionBus.Register(owner, d.Action, d.Run);
            else ActionBus.RemoveOwner(owner);
        }
    }

    /// <summary>For tests and diagnostics: the tool each built-in action belongs to.</summary>
    public static IReadOnlyDictionary<string, string> Tools => All.ToDictionary(d => d.Action.Id, d => d.Tool);
}
