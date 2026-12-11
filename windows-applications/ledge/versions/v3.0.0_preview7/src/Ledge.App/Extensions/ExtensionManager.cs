using Avalonia.Platform.Storage;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia.Controls;
using Ledge.App.Ui;
using Ledge.Core;
using Ledge.Sdk;
using Material.Icons;

namespace Ledge.App.Extensions;

/// <summary>One installed extension: what its manifest says, where it is, and whether it's running.</summary>
public sealed class InstalledExtension
{
    public required ExtensionManifest Manifest { get; set; }
    public required string Folder { get; set; }
    public ExtensionOrigin Origin { get; init; }
    public bool Enabled { get; set; }
    public bool Running { get; set; }
    public string? Error { get; set; }
    /// <summary>Found in the third-party folder without being installed through Ledge (starts turned off).</summary>
    public bool NewlyFound { get; set; }
    internal ILedgeExtension? Instance;
    internal ExtensionContext? Context;
    public List<ExtensionTool> Tools { get; } = new();
    public List<Func<Control>> SettingsPages { get; } = new();
    /// <summary>The tools of a "tool" extension (Ledge's own tool classes), created when it starts.</summary>
    public List<Sill> NativeSills { get; } = new();
    public string Id => Manifest.Id;
    /// <summary>3.0: the person's "Sync data" switch (starts from extension.json "data": {"sync"}).</summary>
    public bool SyncData => AppHost.Settings.IsSyncOn(Id, Manifest.Data?.Sync ?? true);
}

/// <summary>
/// Finds, installs, starts and stops extensions. Extensions live in two folders under %AppData%\Ledge\extensions:
/// "ledge" (extensions that come with Ledge, unpacked from Ledge.exe on first run and on updates) and "third-party"
/// (everything the user installs). Each extension is a folder with extension.json and its DLL; Ledge loads the DLL
/// (from memory, so the file isn't locked) into its own load context that shares Ledge.Sdk and Avalonia with the app.
/// </summary>
public static class ExtensionManager
{
    public static readonly List<InstalledExtension> All = new();
    public static event Action? Changed;
    static ExtensionState _state = new();
    static bool _prepared;

    /// <summary>
    /// The folder of packages that come with this copy of Ledge (2.9): "extensions" next to Ledge.exe. The normal
    /// installer puts the pre-installed tools there, the full installer every extension. LEDGE_PACKAGES overrides it.
    /// </summary>
    public static string PackagesFolder => Environment.GetEnvironmentVariable("LEDGE_PACKAGES") is { Length: > 0 } env ? env : Path.Combine(AppContext.BaseDirectory, "extensions");

    static IEnumerable<string> BuiltInPackages => Directory.Exists(PackagesFolder)
        ? Directory.GetFiles(PackagesFolder).Where(ExtensionCatalog.IsPackageFile).OrderBy(f => f)
        : Enumerable.Empty<string>();

    /// <summary>Before settings load: unpacks built-in extensions, finds installed ones and registers their tools.</summary>
    public static void Prepare()
    {
        if (_prepared) return;
        _prepared = true;
        try
        {
            Directory.CreateDirectory(ExtensionCatalog.BuiltInFolder);
            Directory.CreateDirectory(ExtensionCatalog.ThirdPartyFolder);
            _state = ExtensionCatalog.LoadState();
            InstallBuiltIns();
            Scan();
        }
        catch (Exception ex) { Log.Error("extensions prepare", ex); }
        RegisterTools();
    }

    /// <summary>The file in a built-in extension's folder that names the Ledge build that unpacked it.</summary>
    public const string HostStampFile = ".ledge-host";
    /// <summary>This Ledge's full version, e.g. 2.9.0_UI1.</summary>
    public static string HostVersion =>
        typeof(ExtensionManager).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0] ?? "0";

    internal static void InstallBuiltIns()
    {
        foreach (var res in BuiltInPackages)
        {
            var temp = res;
            try
            {
                var m = ExtensionCatalog.ReadPackage(temp);
                if (_state.RemovedBuiltIns.Contains(m.Id)) continue;
                var dir = Path.Combine(ExtensionCatalog.BuiltInFolder, m.Id);
                var have = ExtensionCatalog.ReadManifest(dir);
                var stamp = Path.Combine(dir, HostStampFile);
                var cmp = have == null ? -1 : ExtensionCatalog.CompareVersions(have.Version, m.Version);
                // 2.9.0_UI1 fix: a package of the same version built for another Ledge (e.g. 2.9.0) is replaced too.
                // Built-in extensions are compiled against this Ledge; an old copy can call code that changed
                // (MissingMethodException at start). Their saved data lives elsewhere and is kept.
                if (cmp > 0) continue;
                if (cmp == 0 && File.Exists(stamp) && File.ReadAllText(stamp).Trim() == HostVersion) continue;
                ExtensionCatalog.Install(temp, ExtensionCatalog.BuiltInFolder);
                try { File.WriteAllText(stamp, HostVersion); } catch (Exception ex) { Log.Error("extension stamp " + m.Id, ex); }
                if (!_state.Enabled.ContainsKey(m.Id)) _state.Enabled[m.Id] = true;
                Log.Info($"extension {m.Id} {m.Version} unpacked");
            }
            catch (Exception ex) { Log.Error("built-in extension " + res, ex); }
        }
        ExtensionCatalog.SaveState(_state);
    }

    static void Scan()
    {
        All.Clear();
        foreach (var (root, origin) in new[] { (ExtensionCatalog.BuiltInFolder, ExtensionOrigin.BuiltIn), (ExtensionCatalog.ThirdPartyFolder, ExtensionOrigin.ThirdParty) })
        {
            foreach (var dir in Directory.GetDirectories(root).OrderBy(d => d))
            {
                var name = Path.GetFileName(dir);
                if (name.StartsWith('.')) { try { Directory.Delete(dir, true); } catch { } continue; } // a half-finished install
                var m = ExtensionCatalog.ReadManifest(dir);
                var problem = ExtensionCatalog.Problem(m);
                if (m == null) { Log.Info($"extension folder {dir}: {problem}"); continue; }
                if (All.Any(e => e.Id == m.Id)) { Log.Info($"extension {m.Id} is in two places; using the first"); continue; }
                var e = new InstalledExtension { Manifest = m, Folder = dir, Origin = origin, Error = problem };
                if (origin == ExtensionOrigin.ThirdParty && !_state.Seen.Contains(m.Id))
                {
                    // copied in by hand: show it, but don't run code nobody turned on
                    e.NewlyFound = true;
                    _state.Seen.Add(m.Id);
                    _state.Enabled[m.Id] = false;
                }
                e.Enabled = problem == null && _state.Enabled.GetValueOrDefault(m.Id, origin == ExtensionOrigin.BuiltIn);
                All.Add(e);
            }
        }
        ExtensionCatalog.SaveState(_state);
    }

    static void RegisterTools() =>
        LedgeSettings.SetExtensionSills(All.Where(e => e.Enabled).SelectMany(e => e.Manifest.Tools.Select(t => ExtensionCatalog.SillId(e.Manifest, t))));

    /// <summary>The installed extension that provides a tool id ("clipboard", "ext:ledge.wallet/wallet"), or null.</summary>
    public static InstalledExtension? OwnerOf(string toolId) =>
        All.FirstOrDefault(e => e.Manifest.Tools.Any(t => ExtensionCatalog.SillId(e.Manifest, t) == toolId));

    /// <summary>The tool is installed and its extension is turned on.</summary>
    public static bool IsToolOn(string toolId) => OwnerOf(toolId) is { Enabled: true };

    /// <summary>
    /// 3.0 (P3): a tool is on or off only through its extension's switch. Before 3.0 a tool could also be "off" in the
    /// tools list (Manage tools, right-click) and Copy Deck had its own switch; those states move to the extension once.
    /// </summary>
    public static void MigrateToolSwitches(LedgeSettings s)
    {
        if (s.ToolSwitchVersion >= 1) return;
        foreach (var e in All.Where(e => e.Enabled).ToList())
        {
            var ids = e.Manifest.Tools.Select(t => ExtensionCatalog.SillId(e.Manifest, t)).ToList();
            var offInList = ids.Count > 0 && ids.All(id => s.KnownSills.Contains(id) && !s.EnabledSills.Contains(id));
            var deckOff = ids.Contains("deck") && !s.DeckEnabled;
            if (!offInList && !deckOff) continue;
            e.Enabled = false;
            _state.Enabled[e.Id] = false;
            Log.Info($"3.0 migration: {e.Id} was turned off in the tools list, so its extension is now off");
        }
        ExtensionCatalog.SaveState(_state);
        RegisterTools();
        s.DeckEnabled = true;
        s.EnabledSills = LedgeSettings.AllSills.ToList();
        s.ToolSwitchVersion = 1;
        s.Save();
    }

    /// <summary>After the app is up: starts every extension that is turned on, and mentions new ones.</summary>
    /// <summary>Extensions left to start after the bar is shown (3.0, I4).</summary>
    static readonly Queue<InstalledExtension> _later = new();

    /// <param name="deferOptional">3.0 (I4): start Ledge's pre-installed extensions now and the others one by one after
    /// the bar is on screen, so a slow tool can't hold the bar up.</param>
    public static void StartAll(bool deferOptional = false)
    {
        foreach (var e in All.Where(e => e.Enabled))
        {
            if (SafeStart.Skip(e)) { e.Error = "Not started: safe mode (Ledge stopped during start twice)."; continue; }
            if (deferOptional && !(e.Origin == ExtensionOrigin.BuiltIn && e.Manifest.Preinstalled)) { _later.Enqueue(e); continue; }
            SafeStart.Loading(e.Id);
            Start(e);
        }
        SafeStart.Loading("");
        if (SafeStart.Active) RegisterTools();
        if (_later.Count > 0) Avalonia.Threading.Dispatcher.UIThread.Post(StartNextLater, Avalonia.Threading.DispatcherPriority.Background);
        foreach (var e in All.Where(e => e.NewlyFound))
            Toast.Show($"New extension found: {e.Manifest.Name}. Turn it on in Settings › Extensions if you trust it.", seconds: 10);
    }

    static readonly System.Diagnostics.Stopwatch _laterClock = new();
    static void StartNextLater()
    {
        if (_later.Count == 0) return;
        if (!_laterClock.IsRunning) _laterClock.Start();
        var e = _later.Dequeue();
        if (e.Enabled && !e.Running)
        {
            var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            SafeStart.Loading(e.Id);
            Start(e);
            SafeStart.Loading("");
            var ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            if (ms > 300) Log.Info($"slow extension start: {e.Id} took {ms:0} ms");
        }
        if (_later.Count > 0) { Avalonia.Threading.Dispatcher.UIThread.Post(StartNextLater, Avalonia.Threading.DispatcherPriority.Background); return; }
        Log.Info($"background extensions started in {_laterClock.ElapsedMilliseconds} ms");
        RegisterTools();
        RefreshBar();
    }

    /// <summary>3.0 (F1): starts again every turned-on extension that failed or stopped. Returns how many were restarted.</summary>
    public static int RestartFailed()
    {
        var n = 0;
        foreach (var e in All.Where(e => e.Enabled && (!e.Running || e.Error != null)).ToList())
        {
            Stop(e); Start(e); n++;
            Log.Info($"refresh: restarted {e.Id} ({(e.Running ? "running" : e.Error)})");
        }
        if (n > 0) RegisterTools();
        return n;
    }

    public static void StopAll() { foreach (var e in All.Where(e => e.Running)) Stop(e); }

    static void Start(InstalledExtension e)
    {
        if (e.Running) return;
        e.Error = null; e.Tools.Clear(); e.SettingsPages.Clear(); e.NativeSills.Clear();
        try
        {
            var alc0 = new ExtensionLoadContext(e.Folder, e.Id);
            if (e.Manifest.IsTool)
            {
                var tasm = alc0.LoadFromBytes(Path.Combine(e.Folder, e.Manifest.Assembly));
                foreach (var name in e.Manifest.Sills)
                {
                    var t = tasm.GetType(name, throwOnError: false) ?? throw new InvalidOperationException($"The tool class {name} isn't in {e.Manifest.Assembly}.");
                    if (!typeof(Sill).IsAssignableFrom(t)) throw new InvalidOperationException($"{name} isn't a Ledge tool (built against another Ledge?).");
                    e.NativeSills.Add((Sill)Activator.CreateInstance(t)!);
                }
                e.Running = true;
                Log.Info($"tool extension {e.Id} {e.Manifest.Version} started: {string.Join(", ", e.NativeSills.Select(x => x.Id))}");
                return;
            }
            var ctx = new ExtensionContext(e);
            var alc = alc0;
            var asm = alc.LoadFromBytes(Path.Combine(e.Folder, e.Manifest.Assembly));
            var type = asm.GetType(e.Manifest.Entry, throwOnError: false) ?? throw new InvalidOperationException($"The class {e.Manifest.Entry} isn't in {e.Manifest.Assembly}.");
            if (!typeof(ILedgeExtension).IsAssignableFrom(type)) throw new InvalidOperationException($"{e.Manifest.Entry} doesn't implement ILedgeExtension (built against another Ledge.Sdk?).");
            var inst = (ILedgeExtension)Activator.CreateInstance(type)!;
            e.Context = ctx; e.Instance = inst;
            inst.Start(ctx);
            e.Running = true;
            Log.Info($"extension {e.Id} {e.Manifest.Version} started with {e.Tools.Count} tool(s)");
        }
        catch (Exception ex)
        {
            var inner = ex is TargetInvocationException { InnerException: { } i } ? i : ex;
            e.Error = "It didn't start: " + inner.Message;
            e.Running = false;
            e.NativeSills.Clear();
            e.Context?.Detach();
            Log.Error("extension start " + e.Id, inner);
        }
    }

    static void Stop(InstalledExtension e)
    {
        if (!e.Running) return;
        try { e.Instance?.Stop(); }
        catch (Exception ex) { Log.Error("extension stop " + e.Id, ex); }
        e.Context?.Detach();
        e.Running = false; e.Instance = null; e.Context = null; e.Tools.Clear(); e.SettingsPages.Clear(); e.NativeSills.Clear();
    }

    /// <summary>Turns an extension on or off now (its tools appear on or leave the bar).</summary>
    public static void SetEnabled(InstalledExtension e, bool on)
    {
        if (on && e.Error != null && !e.Error.StartsWith("It didn't start")) throw new InvalidOperationException(e.Error);
        e.Enabled = on; e.NewlyFound = false;
        _state.Enabled[e.Id] = on;
        ExtensionCatalog.SaveState(_state);
        if (on) Start(e); else Stop(e);
        RegisterTools();
        if (on) AddToBar(e);
        RefreshBar();
    }

    static void AddToBar(InstalledExtension e)
    {
        var s = AppHost.Settings;
        foreach (var t in e.Manifest.Tools)
        {
            var id = ExtensionCatalog.SillId(e.Manifest, t);
            if (!s.EnabledSills.Contains(id)) s.EnabledSills.Add(id);
            if (!s.KnownSills.Contains(id)) s.KnownSills.Add(id);
            if (!s.IsKept(id) && s.CurrentProfile.MainSpace is { } main) main.Items.Add(id);
        }
        s.Save();
    }

    /// <summary>Installs (or updates) a package. Third-party packages go to the third-party folder and are turned on.</summary>
    public static InstalledExtension Install(string package)
    {
        var m = ExtensionCatalog.ReadPackage(package);
        var origin = ExtensionOrigin.ThirdParty;
        if (All.FirstOrDefault(x => x.Id == m.Id) is { } old)
        {
            // an update (2.9): the newer version replaces the files; the extension's data folder is kept
            if (ExtensionCatalog.CompareVersions(m.Version, old.Manifest.Version) < 0)
                throw new InvalidOperationException($"{m.Name} {old.Manifest.Version} is installed; this file is the older {m.Version}.");
            origin = old.Origin;
            Stop(old);
            All.Remove(old);
        }
        else if (m.IsTool && m.Publisher == "Ledge") origin = ExtensionOrigin.BuiltIn;
        _state.RemovedBuiltIns.Remove(m.Id);
        var (manifest, folder) = ExtensionCatalog.Install(package, origin == ExtensionOrigin.BuiltIn ? ExtensionCatalog.BuiltInFolder : ExtensionCatalog.ThirdPartyFolder);
        if (!_state.Seen.Contains(manifest.Id)) _state.Seen.Add(manifest.Id);
        _state.Enabled[manifest.Id] = true;
        ExtensionCatalog.SaveState(_state);
        var e = new InstalledExtension { Manifest = manifest, Folder = folder, Origin = origin, Enabled = true };
        All.Add(e);
        Start(e);
        RegisterTools();
        AddToBar(e);
        RefreshBar();
        return e;
    }

    /// <summary>Removes an extension's folder (and, if asked, the files it saved). Built-in ones stay removed until reinstalled.</summary>
    public static void Uninstall(InstalledExtension e, bool removeData)
    {
        Stop(e);
        All.Remove(e);
        _state.Enabled.Remove(e.Id);
        if (e.Origin == ExtensionOrigin.BuiltIn && !_state.RemovedBuiltIns.Contains(e.Id)) _state.RemovedBuiltIns.Add(e.Id);
        ExtensionCatalog.SaveState(_state);
        try { Directory.Delete(e.Folder, true); } catch (Exception ex) { Log.Error("extension folder delete " + e.Id, ex); }
        if (removeData) try { var d = ExtensionCatalog.DataFolderFor(e.Id); if (Directory.Exists(d)) Directory.Delete(d, true); } catch (Exception ex) { Log.Error("extension data delete " + e.Id, ex); }
        var s = AppHost.Settings;
        var ids = e.Manifest.Tools.Select(t => ExtensionCatalog.SillId(e.Manifest, t)).ToHashSet();
        bool Mine(string id) => ids.Contains(id) || id.StartsWith($"ext:{e.Id}/");
        s.EnabledSills.RemoveAll(Mine);
        s.PinnedSills.RemoveAll(Mine);
        foreach (var sp in s.Profiles.SelectMany(p => p.Spaces)) sp.Items.RemoveAll(Mine);
        RegisterTools();
        s.Save();
        RefreshBar();
    }

    /// <summary>Puts back an extension that came with Ledge after it was uninstalled.</summary>
    public static void RestoreBuiltIns()
    {
        _state.RemovedBuiltIns.Clear();
        ExtensionCatalog.SaveState(_state);
        InstallBuiltIns();
        var before = All.Select(e => e.Id).ToHashSet();
        foreach (var dir in Directory.GetDirectories(ExtensionCatalog.BuiltInFolder))
        {
            var m = ExtensionCatalog.ReadManifest(dir);
            if (m == null || before.Contains(m.Id) || ExtensionCatalog.Problem(m) != null) continue;
            var e = new InstalledExtension { Manifest = m, Folder = dir, Origin = ExtensionOrigin.BuiltIn, Enabled = true };
            _state.Enabled[m.Id] = true;
            All.Add(e); Start(e); RegisterTools(); AddToBar(e);
        }
        ExtensionCatalog.SaveState(_state);
        RefreshBar();
    }

    /// <summary>The bar items for the tools of extensions that are turned on.</summary>
    public static IEnumerable<Sill> Sills() =>
        All.Where(e => e.Enabled).SelectMany(e => e.Manifest.IsTool ? e.NativeSills : e.Manifest.Tools.Select(t => (Sill)new ExtensionSill(e, t))).ToList();

    /// <summary>3.0: turns "Sync data" on or off for an extension and tells the extension.</summary>
    public static void SetSyncData(InstalledExtension e, bool on)
    {
        AppHost.Settings.SyncData[e.Id] = on;
        AppHost.Settings.Save();
        e.Context?.RaiseSyncData(on);
    }

    /// <summary>3.0: the data paths left out of a backup because their extension's "Sync data" is off.</summary>
    public static List<string> SyncExcluded() => All.Where(e => !e.SyncData).SelectMany(e => Ledge.Core.ExtensionData.PathsFor(e.Id)).Distinct().ToList();

    public static void RefreshBar()
    {
        Changed?.Invoke();
        App.Bar?.ReloadSills();
    }

    public static string Describe(InstalledExtension e) =>
        $"{e.Manifest.Name} {e.Manifest.Version}" + (e.Manifest.Publisher.Length > 0 ? " by " + e.Manifest.Publisher : "");
}

/// <summary>Loads an extension's DLLs from memory (so they can be deleted while Ledge runs). Ledge.Sdk, Ledge itself,
/// Avalonia and the .NET libraries come from the app, so the extension and Ledge agree on those types.</summary>
sealed class ExtensionLoadContext : AssemblyLoadContext
{
    readonly string _folder;
    static readonly string[] Shared = { "Ledge", "Ledge.Sdk", "Ledge.Core", "Avalonia", "Material.Icons", "SkiaSharp", "HarfBuzzSharp", "MicroCom", "System", "Microsoft", "netstandard", "mscorlib", "WindowsBase" };

    public ExtensionLoadContext(string folder, string id) : base("ext:" + id) { _folder = folder; }

    public Assembly LoadFromBytes(string path)
    {
        var pdb = Path.ChangeExtension(path, ".pdb");
        using var dll = new MemoryStream(File.ReadAllBytes(path));
        using var sym = File.Exists(pdb) ? new MemoryStream(File.ReadAllBytes(pdb)) : null;
        return LoadFromStream(dll, sym);
    }

    protected override Assembly? Load(AssemblyName name)
    {
        var n = name.Name ?? "";
        if (Shared.Any(s => n == s || n.StartsWith(s + "."))) return null; // the app's copy
        var local = Path.Combine(_folder, n + ".dll");
        return File.Exists(local) ? LoadFromBytes(local) : null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var local = Path.Combine(_folder, unmanagedDllName.EndsWith(".dll") ? unmanagedDllName : unmanagedDllName + ".dll");
        return File.Exists(local) ? LoadUnmanagedDllFromPath(local) : IntPtr.Zero;
    }
}

/// <summary>What one extension sees of Ledge.</summary>
sealed class ExtensionContext : IExtensionContext
{
    readonly InstalledExtension _e;
    bool _attached = true;
    Action? _tick, _locked;

    public ExtensionContext(InstalledExtension e)
    {
        _e = e;
        Directory.CreateDirectory(DataFolder);
        AppHost.Tick += OnTick;
        AppHost.Platform.SessionLocked += OnLocked;
        ServicesChangedAll += OnServicesChanged;
    }

    public bool SyncData => _e.SyncData;
    public event Action<bool>? SyncDataChanged;
    internal void RaiseSyncData(bool on) { if (_attached) try { SyncDataChanged?.Invoke(on); } catch (Exception ex) { global::Ledge.App.Log.Error("extension sync " + _e.Id, ex); } }

    void OnTick() { if (_attached) try { _tick?.Invoke(); } catch (Exception ex) { global::Ledge.App.Log.Error("extension tick " + _e.Id, ex); } }
    void OnLocked() { if (_attached) try { _locked?.Invoke(); } catch (Exception ex) { global::Ledge.App.Log.Error("extension lock " + _e.Id, ex); } }

    public void Detach()
    {
        _attached = false;
        AppHost.Tick -= OnTick;
        AppHost.Platform.SessionLocked -= OnLocked;
        _tick = null; _locked = null;
        foreach (var c in _channels) c.Dispose();
        _channels.Clear();
        ServicesChangedAll -= OnServicesChanged;
        var mine = Services.Where(kv => kv.Value.Owner == _e.Id).Select(kv => kv.Key).ToList();
        foreach (var k in mine) Services.Remove(k);
        if (mine.Count > 0) ServicesChangedAll?.Invoke();
        ActionBus.RemoveOwner(_e.Id);
    }

    public ExtensionManifest Manifest => _e.Manifest;
    public string InstallFolder => _e.Folder;
    public string DataFolder => ExtensionCatalog.DataFolderFor(_e.Id);
    public string LedgeVersion => AppHost.Version;

    public void AddTool(ExtensionTool tool)
    {
        if (_e.Manifest.Tools.All(t => t.Id != tool.Id)) throw new InvalidOperationException($"Tool \"{tool.Id}\" isn't listed in extension.json.");
        _e.Tools.RemoveAll(t => t.Id == tool.Id);
        _e.Tools.Add(tool);
    }

    public void AddSettingsPage(Func<Control> build) => _e.SettingsPages.Add(build);
    public void Toast(string text, int seconds = 4) => global::Ledge.App.Ui.Toast.Show(text, seconds: seconds);
    public void Log(string message) => global::Ledge.App.Log.Info($"[{_e.Id}] {message}");
    public void LogError(string message, Exception? ex = null) { if (ex != null) global::Ledge.App.Log.Error($"[{_e.Id}] {message}", ex); else global::Ledge.App.Log.Info($"[{_e.Id}] error: {message}"); }

    string DataFile(string name)
    {
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains("..")) throw new ArgumentException("Use a plain file name.");
        return Path.Combine(DataFolder, name.EndsWith(".json") ? name : name + ".json");
    }

    public T LoadData<T>(string name) where T : new() => JsonStore.Load<T>(DataFile(name));
    public void SaveData<T>(string name, T value) => JsonStore.Save(DataFile(name), value);
    public string ProtectForUser(string secret) => AppHost.Platform.Protect(secret);
    public string UnprotectForUser(string protectedText) => AppHost.Platform.Unprotect(protectedText);
    public Task CopyTextAsync(string text) => AppHost.Platform.SetClipboardTextAsync(text, addToHistory: true);
    public Task CopySecretAsync(string text, int clearAfterSeconds = 30) => AppHost.Platform.SetSecretTextAsync(text, clearAfterSeconds);
    public void HideFromCapture(TopLevel window, bool hide = true) => AppHost.Platform.ExcludeFromCapture(window, hide);
    public void Open(string pathOrUrl) => AppHost.Platform.Open(pathOrUrl);

    /// <summary>For tests: the next file dialog answers with this instead of showing.</summary>
    internal static Func<string, string?>? FakeFileDialog;

    static Avalonia.Controls.TopLevel? DialogOwner() =>
        (Avalonia.Controls.TopLevel?)Avalonia.Application.Current?.ApplicationLifetime switch
        {
            Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d => d.Windows.LastOrDefault(w => w.IsActive) ?? App.Bar,
            _ => App.Bar,
        };

    public async Task<string?> PickFileAsync(string title, string filterName, params string[] patterns)
    {
        if (FakeFileDialog != null) return FakeFileDialog(title);
        var owner = DialogOwner();
        if (owner == null) return null;
        return await BarWindow.HoldPopup(async () =>
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = title, AllowMultiple = false,
                FileTypeFilter = patterns.Length > 0 ? new[] { new Avalonia.Platform.Storage.FilePickerFileType(filterName) { Patterns = patterns } } : null,
            });
            return files.FirstOrDefault()?.TryGetLocalPath();
        });
    }

    public async Task<string?> PickSaveFileAsync(string title, string suggestedName, string filterName, params string[] patterns)
    {
        if (FakeFileDialog != null) return FakeFileDialog(title);
        var owner = DialogOwner();
        if (owner == null) return null;
        return await BarWindow.HoldPopup(async () =>
        {
            var f = await owner.StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = title, SuggestedFileName = suggestedName,
                FileTypeChoices = patterns.Length > 0 ? new[] { new Avalonia.Platform.Storage.FilePickerFileType(filterName) { Patterns = patterns } } : null,
            });
            return f?.TryGetLocalPath();
        });
    }
    public void ShowTool(string toolId) => App.Bar?.ShowPanel(ExtensionCatalog.SillId(_e.Id, toolId));
    public void RefreshBar() => App.Bar?.Build();
    public event Action Tick { add => _tick += value; remove => _tick -= value; }
    public double IdleSeconds => AppHost.Platform.IdleSeconds();
    public event Action SessionLocked { add => _locked += value; remove => _locked -= value; }

    // services one extension offers others: keyed by the SDK interface
    internal static readonly Dictionary<Type, (string Owner, object Service)> Services = new();
    internal static event Action? ServicesChangedAll;
    Action? _servicesChanged;
    void OnServicesChanged() { if (_attached) try { _servicesChanged?.Invoke(); } catch (Exception ex) { global::Ledge.App.Log.Error("extension services " + _e.Id, ex); } }

    public void ProvideService<T>(T service) where T : class
    {
        if (!typeof(T).IsInterface || typeof(T).Assembly != typeof(IExtensionContext).Assembly) throw new ArgumentException("Services must be Ledge.Sdk interfaces.");
        Services[typeof(T)] = (_e.Id, service);
        ServicesChangedAll?.Invoke();
    }

    ActionBus.ForOwner? _bus;
    public T? GetService<T>() where T : class
    {
        if (typeof(T) == typeof(IActionBus)) return (T)(object)(_bus ??= new ActionBus.ForOwner(_e.Id));
        return Services.TryGetValue(typeof(T), out var s) ? s.Service as T : null;
    }
    public event Action ServicesChanged { add => _servicesChanged += value; remove => _servicesChanged -= value; }

    readonly List<BrowserChannel> _channels = new();
    public IBrowserChannel OpenBrowserChannel(string hostName, IReadOnlyList<string> browserExtensionIds, string description)
    {
        var c = new BrowserChannel(hostName, browserExtensionIds, description);
        _channels.Add(c);
        return c;
    }
}


/// <summary>An extension's tool on the bar.</summary>
public sealed class ExtensionSill : Sill
{
    readonly InstalledExtension _e;
    readonly ManifestTool _t;
    public ExtensionSill(InstalledExtension e, ManifestTool t) { _e = e; _t = t; }
    public InstalledExtension Extension => _e;
    ExtensionTool? Tool => _e.Tools.FirstOrDefault(x => x.Id == _t.Id);

    public override string Id => ExtensionCatalog.SillId(_e.Id, _t.Id);
    public override string Title => Safe(() => Tool?.Title, null) ?? _t.Title;
    public override MaterialIconKind Icon => Enum.TryParse<MaterialIconKind>(Safe(() => Tool?.Icon, null) ?? _t.Icon, true, out var k) ? k : MaterialIconKind.PuzzleOutline;
    public override string? IconColor => Ledge.Core.ToolIconColours.For(_t.Id, _t.IconColor, ownTool: _e.Manifest.Publisher == "Ledge");

    static readonly HashSet<string> Warned = new();
    public override string? IconPicture(string kind)
    {
        var declared = kind == "3d" ? _t.Icon3D : _t.IconFlat;
        if (Ledge.Core.ToolIconRules.Resolve(_e.Folder, declared) is { } file)
        {
            if (Ledge.Core.ToolIconRules.Check(file) is not { } why) return file;
            if (Warned.Add(file)) Log.Info($"extension {_e.Id}: {kind} icon {declared} not used ({why}); the normal icon is shown");
        }
        return _e.Manifest.Publisher == "Ledge" ? OwnPicture(kind, _t.Id) : null;
    }
    public override string Description => Safe(() => Tool?.Description, null) is { Length: > 0 } d ? d : _e.Manifest.Description;
    public override string? BarText => Safe(() => Tool?.BarText, null);
    public override bool IsLive => Safe(() => Tool?.IsLive ?? false, false);
    public override bool SensitivePanel => Safe(() => Tool?.Sensitive ?? false, false);
    public override Control? CreateInline(bool vertical) => Safe(() => Tool?.CreateInline(vertical), null);

    public override Control CreatePanel()
    {
        if (Tool is not { } t)
            return U.Col(8, U.Text(_t.Title, 16), U.Caption(_e.Error ?? "This extension hasn't started."),
                U.Btn("Open Settings › Extensions", () => SettingsWindow.ShowPage("extensions"), MaterialIconKind.PuzzleOutline));
        try { return t.CreatePanel(); }
        catch (Exception ex) { Log.Error("extension panel " + Id, ex); return U.Col(8, U.Text(_t.Title, 16), U.Caption("This tool failed to open: " + ex.Message)); }
    }

    T Safe<T>(Func<T> f, T fallback) { try { return f(); } catch (Exception ex) { Log.Error("extension " + Id, ex); return fallback; } }
}
