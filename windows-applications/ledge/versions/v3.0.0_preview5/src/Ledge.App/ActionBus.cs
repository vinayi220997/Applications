using Avalonia.Threading;
using Ledge.Sdk;

namespace Ledge.App;

/// <summary>
/// 3.0 (A5): the one list of named actions. Ledge's own tools register here directly; extensions get an
/// <see cref="IActionBus"/> through their context (their actions go away when they stop). The browser companion
/// runs actions by id.
/// </summary>
public static class ActionBus
{
    sealed record Entry(LedgeAction Action, Func<ActionInput, Task<ActionResult>> Run, string Owner);
    static readonly Dictionary<string, Entry> _all = new(StringComparer.OrdinalIgnoreCase);
    public static event Action? Changed;

    public static void Register(string owner, LedgeAction action, Func<ActionInput, Task<ActionResult>> run)
    {
        lock (_all) _all[action.Id] = new Entry(action, run, owner);
        Changed?.Invoke();
    }

    public static void RemoveOwner(string owner)
    {
        lock (_all) foreach (var k in _all.Where(x => x.Value.Owner == owner).Select(x => x.Key).ToList()) _all.Remove(k);
        Changed?.Invoke();
    }

    public static IReadOnlyList<LedgeAction> Actions { get { lock (_all) return _all.Values.Select(e => e.Action).OrderBy(a => a.Id).ToList(); } }

    public static async Task<ActionResult> RunAsync(string id, ActionInput input)
    {
        Entry? e;
        lock (_all) _all.TryGetValue(id, out e);
        if (e == null) return ActionResult.Fail($"Nothing in Ledge offers \"{id}\" right now (the tool may be turned off).");
        try
        {
            if (Dispatcher.UIThread.CheckAccess()) return await e.Run(input);
            return await Dispatcher.UIThread.InvokeAsync(() => e.Run(input));
        }
        catch (Exception ex)
        {
            if (!Extensions.ToolGuard.Handle(ex)) Log.Error("action " + id, ex);
            return ActionResult.Fail("That didn't work: " + ex.Message);
        }
    }

    /// <summary>The bus as an extension sees it: registrations belong to that extension.</summary>
    public sealed class ForOwner : IActionBus
    {
        readonly string _owner;
        public ForOwner(string owner) => _owner = owner;
        public void Register(LedgeAction action, Func<ActionInput, Task<ActionResult>> run) => ActionBus.Register(_owner, action, run);
        public IReadOnlyList<LedgeAction> Actions => ActionBus.Actions;
        public Task<ActionResult> RunAsync(string id, ActionInput input) => ActionBus.RunAsync(id, input);
    }
}
