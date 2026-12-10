using Avalonia.Controls;

namespace Ledge.Sdk;

/// <summary>
/// The entry point of an extension. Ledge creates one instance of the class named in extension.json ("entry"),
/// calls <see cref="Start"/> when the extension is turned on (at startup, or when the user enables or installs it)
/// and <see cref="Stop"/> when it is turned off or Ledge exits.
/// </summary>
public interface ILedgeExtension
{
    void Start(IExtensionContext context);
    void Stop();
}

/// <summary>What Ledge offers an extension. Everything here runs on the UI thread unless it says otherwise.</summary>
public interface IExtensionContext
{
    /// <summary>The extension's manifest (extension.json).</summary>
    ExtensionManifest Manifest { get; }
    /// <summary>3.0: the person's "Sync data" switch: true when this extension's data goes into exports and backups.</summary>
    bool SyncData => true;
    /// <summary>3.0: raised (on the UI thread) when the person turns "Sync data" on or off.</summary>
    event Action<bool>? SyncDataChanged { add { } remove { } }
    /// <summary>The folder the extension was installed into (read-only in spirit: updates replace it).</summary>
    string InstallFolder { get; }
    /// <summary>A private folder for the extension's own files; kept across updates, removed on uninstall if the user says so.</summary>
    string DataFolder { get; }
    /// <summary>Ledge's version, e.g. "2.7.0".</summary>
    string LedgeVersion { get; }

    /// <summary>Adds a tool to the bar (and to Settings › Tools). Call from <see cref="ILedgeExtension.Start"/>.</summary>
    void AddTool(ExtensionTool tool);
    /// <summary>Adds a page under Settings › Extensions › (this extension).</summary>
    void AddSettingsPage(Func<Control> build);

    /// <summary>A short message at the corner of the screen.</summary>
    void Toast(string text, int seconds = 4);
    void Log(string message);
    /// <summary>Writes an error to Ledge's log. Never pass secrets: the log is a plain text file.</summary>
    void LogError(string message, Exception? ex = null);

    /// <summary>Reads JSON saved with <see cref="SaveData{T}"/>, or a new T.</summary>
    T LoadData<T>(string name) where T : new();
    /// <summary>Saves JSON in the data folder (written to a temporary file and moved, so a crash never leaves half a file).</summary>
    void SaveData<T>(string name, T value);

    /// <summary>Encrypts a short secret for this Windows user (DPAPI). Use for tokens and API keys, not for large data.</summary>
    string ProtectForUser(string secret);
    string UnprotectForUser(string protectedText);

    /// <summary>Copies ordinary text (it shows in clipboard history like any copy).</summary>
    Task CopyTextAsync(string text);
    /// <summary>Copies a secret: kept out of Ledge's and Windows' clipboard history and cloud clipboard,
    /// and cleared after <paramref name="clearAfterSeconds"/> if it is still on the clipboard.</summary>
    Task CopySecretAsync(string text, int clearAfterSeconds = 30);

    /// <summary>Hides a window from screenshots, recordings and screen sharing (Windows 10 2004 and later).</summary>
    void HideFromCapture(TopLevel window, bool hide = true);
    /// <summary>Asks for a file to open (the tool's panel stays open while the dialog shows). Null when cancelled.
    /// <paramref name="patterns"/> like "*.csv".</summary>
    Task<string?> PickFileAsync(string title, string filterName, params string[] patterns);
    /// <summary>Asks where to save a file. Null when cancelled.</summary>
    Task<string?> PickSaveFileAsync(string title, string suggestedName, string filterName, params string[] patterns);
    /// <summary>Opens a link or file with its usual app.</summary>
    void Open(string pathOrUrl);
    /// <summary>Opens this extension's tool panel on the bar.</summary>
    void ShowTool(string toolId);
    /// <summary>Asks Ledge to re-read the tool's bar text, icon and live state now.</summary>
    void RefreshBar();

    /// <summary>Fires once a second on the UI thread while the extension is on.</summary>
    event Action Tick;
    /// <summary>Seconds since the user last used the keyboard or mouse anywhere (0 when unknown).</summary>
    double IdleSeconds { get; }
    /// <summary>Fires when Windows locks or the user signs out, and when the PC goes to sleep.</summary>
    event Action SessionLocked;

    /// <summary>A channel to a Chrome or Edge extension through native messaging (see the developer guide).
    /// <paramref name="hostName"/> is the native host name the browser extension connects to (e.g. "com.ledge.downloads");
    /// <paramref name="browserExtensionIds"/> are the browser extension ids allowed to connect.</summary>
    IBrowserChannel OpenBrowserChannel(string hostName, IReadOnlyList<string> browserExtensionIds, string description);

    /// <summary>Offers a service to other extensions (T must be an interface from Ledge.Sdk, such as <see cref="ISecretVault"/>).</summary>
    void ProvideService<T>(T service) where T : class;
    /// <summary>A service another extension offers, or null when none is turned on.</summary>
    T? GetService<T>() where T : class;
    /// <summary>Fires when services appear or go away (an extension was turned on or off).</summary>
    event Action ServicesChanged;
}

/// <summary>A saved login offered for a web page (no password: that is asked for separately).</summary>
public sealed record LoginHint(string Id, string Title, string Username, string Host);

/// <summary>
/// Logins for the browser companion's suggestions (2.9), offered by the Password Wallet. Only works while the wallet
/// is unlocked; passwords are given one at a time, when the user picks a login.
/// </summary>
public interface IPasswordProvider
{
    bool IsUnlocked { get; }
    /// <summary>Saved logins whose site matches the page's origin (same host, or a parent domain like example.com for login.example.com).</summary>
    IReadOnlyList<LoginHint> LoginsFor(string origin);
    /// <summary>The username and password of one login, or null.</summary>
    (string Username, string Password)? Secret(string id);
    /// <summary>Saves a login the user agreed to save in the browser. Returns "added", "updated", "same" or why not.</summary>
    string Save(string origin, string username, string password);
    /// <summary>Opens the wallet's unlock prompt.</summary>
    void RequestUnlock();
}

/// <summary>
/// The Password Wallet's locked store, offered to other extensions (Secure Notes uses it). Data protected here is
/// encrypted with a key that never leaves the wallet: AES-256-GCM with a key derived for each <c>purpose</c> from the
/// wallet's master key, so it can only be read while the wallet is unlocked with the master password or recovery key.
/// </summary>
public interface ISecretVault
{
    bool IsSetUp { get; }
    bool IsUnlocked { get; }
    event Action Locked;
    event Action Unlocked;
    /// <summary>Opens the wallet's unlock prompt (setting it up first if needed).</summary>
    void RequestUnlock();
    /// <summary>Asks for the master password again even when unlocked (for hidden items). True when it was entered correctly.</summary>
    Task<bool> ConfirmIdentityAsync(string reason);
    /// <summary>Encrypts while unlocked; throws when locked.</summary>
    byte[] Protect(byte[] plain, string purpose);
    /// <summary>Decrypts while unlocked; throws when locked or when the data was changed.</summary>
    byte[] Unprotect(byte[] sealedData, string purpose);
    /// <summary>The user is active in a tool that uses the vault: restarts the auto-lock timer.</summary>
    void Touch();
}

/// <summary>Native messaging between Ledge and a browser extension. Ledge.exe is the native host the browser starts;
/// it passes the messages to and from this channel. Messages are JSON text (at most 1 MB from Ledge to the browser).</summary>
public interface IBrowserChannel : IDisposable
{
    /// <summary>The host is registered with Chrome and Edge for this Windows user.</summary>
    bool IsRegistered { get; }
    /// <summary>Registers the native host with Chrome and Edge (current user, no admin rights). Returns what was done, in words.</summary>
    string Register();
    /// <summary>Removes the registration.</summary>
    void Unregister();
    /// <summary>Browser connections that are open now.</summary>
    IReadOnlyList<IBrowserPort> Ports { get; }
    /// <summary>A browser connected (raised on the UI thread).</summary>
    event Action<IBrowserPort> Connected;
}

public interface IBrowserPort
{
    /// <summary>"Chrome", "Edge" or another name the browser extension reported; "Browser" until it says.</summary>
    string Browser { get; }
    /// <summary>chrome-extension://id/ of the extension that connected.</summary>
    string Origin { get; }
    bool IsOpen { get; }
    void Send(string json);
    /// <summary>A message from the browser (raised on the UI thread).</summary>
    event Action<string> Message;
    event Action Closed;
}

/// <summary>A tool on the bar: an icon, an optional short text, and a panel that opens when it's clicked.</summary>
public abstract class ExtensionTool
{
    /// <summary>Unique within the extension (letters, digits, '-').</summary>
    public abstract string Id { get; }
    public abstract string Title { get; }
    /// <summary>A Material Design icon name, e.g. "Download", "Lock", "NoteTextOutline" (see pictogrammers.com/library/mdi).</summary>
    public virtual string Icon => "PuzzleOutline";
    public virtual string Description => "";
    /// <summary>Short live text next to the icon, or null.</summary>
    public virtual string? BarText => null;
    /// <summary>Doing something right now (the smart bar keeps it in front).</summary>
    public virtual bool IsLive => false;
    /// <summary>The panel may show secrets: it is hidden from screenshots and screen sharing.</summary>
    public virtual bool Sensitive => false;
    /// <summary>The panel shown when the tool is clicked. Called each time the panel opens.</summary>
    public abstract Control CreatePanel();
    /// <summary>Small controls shown on the bar itself, or null.</summary>
    public virtual Control? CreateInline(bool vertical) => null;
}

/// <summary>extension.json, the file every extension folder or .ledgeext package has at its root.</summary>
public sealed class ExtensionManifest
{
    /// <summary>Unique id, lower case: "publisher.name" (letters, digits, '.', '-').</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string Publisher { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>The DLL, relative to the extension folder.</summary>
    public string Assembly { get; set; } = "";
    /// <summary>Full name of the class that implements <see cref="ILedgeExtension"/>.</summary>
    public string Entry { get; set; } = "";
    /// <summary>Lowest Ledge.Sdk version it needs, e.g. "1.0".</summary>
    public string Sdk { get; set; } = "1.0";
    /// <summary>The tools it adds (ids and titles), so Ledge can place them on the bar before the extension starts.</summary>
    public List<ManifestTool> Tools { get; set; } = new();
    /// <summary>What it does that the user should know before installing: "clipboard", "network", "files", "browser", "secrets".</summary>
    public List<string> Permissions { get; set; } = new();
    public string Homepage { get; set; } = "";
    /// <summary>"sdk" (default): an extension built on Ledge.Sdk with an <see cref="Entry"/> class.
    /// "tool": a tool that comes from Ledge itself, built against Ledge (its <see cref="Sills"/> are Ledge tool classes).</summary>
    public string Kind { get; set; } = "sdk";
    /// <summary>For "tool" extensions: full names of the tool classes to create.</summary>
    public List<string> Sills { get; set; } = new();
    /// <summary>Comes with the normal installer (true) or is installed by hand / with the full installer (false).</summary>
    public bool Preinstalled { get; set; }
    /// <summary>3.0: optional, about the extension's data in exports and backups. See <see cref="ManifestData"/>.</summary>
    public ManifestData? Data { get; set; }
    /// <summary>True for a "tool" extension.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsTool => string.Equals(Kind, "tool", StringComparison.OrdinalIgnoreCase);
}

public sealed class ManifestTool
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Icon { get; set; } = "PuzzleOutline";
    /// <summary>Optional "#RRGGBB": shown when the person picks Colourful tool icons (3.0.0_UI1). Leave out to keep the normal icon.</summary>
    public string? IconColor { get; set; }
    /// <summary>Optional: a 3D picture for the "3D" icon style, a path inside the package such as "icons/tool-3d.png".
    /// PNG, square, 32 to 256 px (64 recommended), at most 200 KB. Leave out to keep the normal icon.</summary>
    public string? Icon3D { get; set; }
    /// <summary>Optional: a flat colour picture for the "Flat" icon style, same rules as <see cref="Icon3D"/>.</summary>
    public string? IconFlat { get; set; }
}

/// <summary>3.0: "data" in extension.json: whether the extension's data goes into exports and backups by default.</summary>
public sealed class ManifestData
{
    /// <summary>Where the person's "Sync data" switch starts. false for caches or big files. The person can always change it.</summary>
    public bool Sync { get; set; } = true;
    /// <summary>What the data is, in a few words ("Your projects and tasks"). Shown in the export list.</summary>
    public string Description { get; set; } = "";
}
