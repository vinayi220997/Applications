using System.Text.Json;

namespace Ledge.Core;

// ---------------------------------------------------------------- Launcher (App Groups + Tab Groups)

/// <summary>Tool = one of Ledge's own tools (Target is the tool id).</summary>
public enum LaunchKind { App, File, Folder, Url, Tool }

public sealed class LaunchItem
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    public string Arguments { get; set; } = "";
    public LaunchKind Kind { get; set; }

    public static LaunchItem FromTarget(string target)
    {
        target = target.Trim().Trim('"');
        if (ClipClassifier.IsUrl(target))
            return new LaunchItem { Target = target, Kind = LaunchKind.Url, Name = new Uri(target).Host.Replace("www.", "") };
        var ext = Path.GetExtension(target).ToLowerInvariant();
        var kind = Directory.Exists(target) || target.EndsWith('\\') || target.EndsWith('/') ? LaunchKind.Folder
            : ext is ".exe" or ".lnk" or ".bat" or ".cmd" or ".appref-ms" or ".url" ? LaunchKind.App
            : LaunchKind.File;
        var name = kind == LaunchKind.Folder ? new DirectoryInfo(target.TrimEnd('\\', '/')).Name : Path.GetFileNameWithoutExtension(target);
        return new LaunchItem { Target = target, Kind = kind, Name = string.IsNullOrEmpty(name) ? target : name };
    }

    public static LaunchItem ForTool(string toolId, string title) => new() { Target = toolId, Kind = LaunchKind.Tool, Name = title };
}

/// <summary>An App Group: apps, files, folders, links and Ledge tools opened together with one click.</summary>
public sealed class LaunchGroup
{
    public string Id { get; set; } = NewId();
    public string Name { get; set; } = "Group";
    /// <summary>Material icon name, or empty to use the first item's icon.</summary>
    public string Icon { get; set; } = "";
    public List<LaunchItem> Items { get; set; } = new();

    internal static string NewId() => Guid.NewGuid().ToString("N")[..12];
}

/// <summary>A Tab Group: up to <see cref="LauncherStore.MaxTabTools"/> tools shown as one parent tab in the Maximum view, switched with a dropdown.</summary>
public sealed class TabGroup
{
    public string Id { get; set; } = LaunchGroup.NewId();
    public string Name { get; set; } = "Tab group";
    public string Icon { get; set; } = "";
    public List<string> Tools { get; set; } = new();
    /// <summary>The tool shown when the group's tab is selected (the last one the user picked).</summary>
    public string LastTool { get; set; } = "";
    /// <summary>The built-in "Clipboard" group (Clipboard History + Copy Deck). It can be edited but not deleted.</summary>
    public bool IsDefault { get; set; }

    public string CurrentTool => Tools.Contains(LastTool) ? LastTool : Tools.FirstOrDefault() ?? "";
}

/// <summary>What's saved in launcher.json from 2.0 on. Version 1 files were a bare list of app groups.</summary>
public sealed class LauncherData
{
    public int Version { get; set; } = LauncherStore.CurrentVersion;
    public List<LaunchGroup> AppGroups { get; set; } = new();
    public List<TabGroup> TabGroups { get; set; } = new();
}

public sealed class LauncherStore
{
    public const int CurrentVersion = 2;
    public const int MaxTabTools = 5;
    public const string DefaultGroupId = "clipboard";

    readonly string _path;
    readonly LauncherData _data;
    /// <summary>App Groups (the groups the old App launcher had).</summary>
    public List<LaunchGroup> Groups => _data.AppGroups;
    public List<TabGroup> TabGroups => _data.TabGroups;
    /// <summary>Set when an older file was upgraded on load (a copy of the old file is kept as launcher.v1.json).</summary>
    public bool Migrated { get; }
    public event Action? Changed;

    public LauncherStore(string? path = null)
    {
        _path = path ?? AppPaths.File("launcher.json");
        _data = new LauncherData();
        try
        {
            if (File.Exists(_path))
            {
                var text = File.ReadAllText(_path);
                if (text.TrimStart().StartsWith('['))
                {
                    _data.AppGroups = JsonSerializer.Deserialize<List<LaunchGroup>>(text, JsonStore.Options) ?? new();
                    try { File.Copy(_path, Path.Combine(Path.GetDirectoryName(_path)!, "launcher.v1.json"), true); } catch { }
                    Migrated = true;
                }
                else _data = JsonSerializer.Deserialize<LauncherData>(text, JsonStore.Options) ?? new();
            }
        }
        catch (Exception)
        {
            try { File.Copy(_path, _path + ".corrupt", true); } catch { }
            _data = new LauncherData();
        }
        Normalize();
        if (Migrated || _data.Version != CurrentVersion) { _data.Version = CurrentVersion; Migrated = true; SaveQuiet(); }
    }

    void Normalize()
    {
        _data.AppGroups ??= new();
        _data.TabGroups ??= new();
        var seen = new HashSet<string>();
        foreach (var g in _data.AppGroups.ToList())
        {
            if (g == null) { _data.AppGroups.Remove(g!); continue; }
            g.Items ??= new(); g.Name ??= "Group"; g.Icon ??= "";
            if (string.IsNullOrEmpty(g.Id) || !seen.Add(g.Id)) { g.Id = LaunchGroup.NewId(); seen.Add(g.Id); }
        }
        foreach (var t in _data.TabGroups.ToList())
        {
            if (t == null) { _data.TabGroups.Remove(t!); continue; }
            t.Name ??= "Tab group"; t.Icon ??= ""; t.LastTool ??= "";
            t.Tools = (t.Tools ?? new()).Where(LedgeSettings.AllSills.Contains).Distinct().Take(MaxTabTools).ToList();
            if (string.IsNullOrEmpty(t.Id) || !seen.Add(t.Id)) { t.Id = LaunchGroup.NewId(); seen.Add(t.Id); }
            t.IsDefault = t.Id == DefaultGroupId;
        }
        if (_data.TabGroups.All(t => t.Id != DefaultGroupId))
            _data.TabGroups.Insert(0, new TabGroup { Id = DefaultGroupId, Name = "Clipboard", Icon = "ClipboardTextMultipleOutline", Tools = { "clipboard", "deck" }, LastTool = "clipboard", IsDefault = true });
    }

    // ------------------------------------------------------------ App Groups

    public LaunchGroup AddGroup(string name)
    {
        var g = new LaunchGroup { Name = Unique(name, "Group", Groups.Select(x => x.Name)) };
        Groups.Add(g);
        Save();
        return g;
    }

    public void RemoveGroup(LaunchGroup g) { Groups.Remove(g); Save(); }

    public void Rename(LaunchGroup g, string name) { if (!string.IsNullOrWhiteSpace(name)) { g.Name = name.Trim(); Save(); } }

    public void SetIcon(LaunchGroup g, string icon) { g.Icon = icon ?? ""; Save(); }

    public LaunchItem AddItem(LaunchGroup g, string target)
    {
        var item = LaunchItem.FromTarget(target);
        return AddItem(g, item);
    }

    public LaunchItem AddItem(LaunchGroup g, LaunchItem item)
    {
        var existing = g.Items.FirstOrDefault(i => i.Kind == item.Kind && string.Equals(i.Target, item.Target, StringComparison.OrdinalIgnoreCase));
        if (existing == null) g.Items.Add(item);
        Save();
        return existing ?? item;
    }

    public void RemoveItem(LaunchGroup g, LaunchItem item) { g.Items.Remove(item); Save(); }

    public void MoveItem(LaunchGroup g, LaunchItem item, int delta)
    {
        var i = g.Items.IndexOf(item); var j = i + delta;
        if (i < 0 || j < 0 || j >= g.Items.Count) return;
        g.Items.RemoveAt(i); g.Items.Insert(j, item);
        Save();
    }

    public void Move(LaunchGroup g, int delta) { if (MoveIn(Groups, g, delta)) Save(); }

    public LaunchGroup Duplicate(LaunchGroup g)
    {
        var copy = new LaunchGroup
        {
            Name = Unique(g.Name + " copy", "Group", Groups.Select(x => x.Name)), Icon = g.Icon,
            Items = g.Items.Select(i => new LaunchItem { Name = i.Name, Target = i.Target, Arguments = i.Arguments, Kind = i.Kind }).ToList(),
        };
        Groups.Insert(Groups.IndexOf(g) + 1, copy);
        Save();
        return copy;
    }

    /// <summary>The distinct items "Open all" should start: duplicates (same kind and target) are opened once.</summary>
    public static IReadOnlyList<LaunchItem> ToOpen(LaunchGroup g) =>
        g.Items.GroupBy(i => (i.Kind, i.Target.ToLowerInvariant())).Select(x => x.First()).ToList();

    // ------------------------------------------------------------ Tab Groups

    public TabGroup? TabGroup(string id) => TabGroups.FirstOrDefault(t => t.Id == id);
    public TabGroup DefaultTabGroup => TabGroup(DefaultGroupId)!;

    public TabGroup AddTabGroup(string name, IEnumerable<string>? tools = null)
    {
        var list = (tools ?? Array.Empty<string>()).Where(LedgeSettings.AllSills.Contains).Distinct().ToList();
        if (list.Count > MaxTabTools) throw new InvalidOperationException($"A tab group can hold at most {MaxTabTools} tools.");
        var t = new TabGroup { Name = Unique(name, "Tab group", TabGroups.Select(x => x.Name)), Tools = list, LastTool = list.FirstOrDefault() ?? "" };
        TabGroups.Add(t);
        Save();
        return t;
    }

    /// <summary>Adds a tool to a tab group. False when it's already there, unknown, or the group is full (5 tools).</summary>
    public bool AddTool(TabGroup t, string toolId)
    {
        if (!LedgeSettings.AllSills.Contains(toolId) || t.Tools.Contains(toolId) || t.Tools.Count >= MaxTabTools) return false;
        t.Tools.Add(toolId);
        if (t.Tools.Count == 1) t.LastTool = toolId;
        Save();
        return true;
    }

    public void RemoveTool(TabGroup t, string toolId)
    {
        if (!t.Tools.Remove(toolId)) return;
        if (t.LastTool == toolId) t.LastTool = t.Tools.FirstOrDefault() ?? "";
        Save();
    }

    public void MoveTool(TabGroup t, string toolId, int delta)
    {
        var i = t.Tools.IndexOf(toolId); var j = i + delta;
        if (i < 0 || j < 0 || j >= t.Tools.Count) return;
        t.Tools.RemoveAt(i); t.Tools.Insert(j, toolId);
        Save();
    }

    public void SetLastTool(TabGroup t, string toolId)
    {
        if (!t.Tools.Contains(toolId) || t.LastTool == toolId) return;
        t.LastTool = toolId;
        Save();
    }

    public void Rename(TabGroup t, string name) { if (!string.IsNullOrWhiteSpace(name)) { t.Name = name.Trim(); Save(); } }
    public void SetIcon(TabGroup t, string icon) { t.Icon = icon ?? ""; Save(); }
    public void Move(TabGroup t, int delta) { if (MoveIn(TabGroups, t, delta)) Save(); }

    /// <summary>Deletes the group's configuration only (never the tools' own data). The default Clipboard group can't be deleted.</summary>
    public bool RemoveTabGroup(TabGroup t)
    {
        if (t.IsDefault) return false;
        var ok = TabGroups.Remove(t);
        if (ok) Save();
        return ok;
    }

    public TabGroup Duplicate(TabGroup t)
    {
        var copy = new TabGroup { Name = Unique(t.Name + " copy", "Tab group", TabGroups.Select(x => x.Name)), Icon = t.Icon, Tools = t.Tools.ToList(), LastTool = t.LastTool };
        TabGroups.Insert(TabGroups.IndexOf(t) + 1, copy);
        Save();
        return copy;
    }

    /// <summary>The tab groups that contain the tool, in order.</summary>
    public IEnumerable<TabGroup> GroupsWith(string toolId) => TabGroups.Where(t => t.Tools.Contains(toolId));

    // ------------------------------------------------------------ shared

    static bool MoveIn<T>(List<T> list, T item, int delta)
    {
        var i = list.IndexOf(item);
        var j = Math.Clamp(i + delta, 0, list.Count - 1);
        if (i < 0 || i == j) return false;
        list.RemoveAt(i); list.Insert(j, item);
        return true;
    }

    static string Unique(string? name, string fallback, IEnumerable<string> taken)
    {
        var set = taken.ToHashSet();
        var baseName = string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();
        var unique = baseName;
        for (var n = 2; set.Contains(unique); n++) unique = $"{baseName} {n}";
        return unique;
    }

    void SaveQuiet() { try { JsonStore.Save(_path, _data); } catch { } }

    public void Save() { JsonStore.Save(_path, _data); Changed?.Invoke(); }
}
