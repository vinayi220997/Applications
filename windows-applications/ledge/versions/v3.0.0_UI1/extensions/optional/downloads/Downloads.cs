using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Sdk;

namespace Ledge.Ext.Downloads;

/// <summary>One download as the browser reports it (chrome.downloads.DownloadItem, trimmed).</summary>
public sealed class DownloadRecord
{
    public string Browser { get; set; } = "";
    public int Id { get; set; }
    public string Url { get; set; } = "";
    public string FinalUrl { get; set; } = "";
    public string Filename { get; set; } = "";
    public string Mime { get; set; } = "";
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    /// <summary>in_progress, interrupted or complete.</summary>
    public string State { get; set; } = "";
    public bool Paused { get; set; }
    public bool CanResume { get; set; }
    public string? Error { get; set; }
    public long BytesReceived { get; set; }
    public long TotalBytes { get; set; }
    public bool Exists { get; set; } = true;
    public string Danger { get; set; } = "safe";
    /// <summary>The browser no longer lists it (cleared from its history); Ledge keeps it.</summary>
    public bool Erased { get; set; }

    [JsonIgnore] public string Key => Browser + ":" + Id;
    [JsonIgnore] public string Name => Filename.Length > 0 ? Path.GetFileName(Filename.Replace('\\', '/')) is { Length: > 0 } n ? n : Filename : NameFromUrl(Url);
    [JsonIgnore] public DateTime Started => DateTime.TryParse(StartTime, out var d) ? d.ToLocalTime() : DateTime.MinValue;
    [JsonIgnore] public bool InProgress => State == "in_progress";
    [JsonIgnore] public bool Failed => State == "interrupted";
    [JsonIgnore] public bool Done => State == "complete";

    static string NameFromUrl(string u) { try { var n = Path.GetFileName(new Uri(u).AbsolutePath); return n.Length > 0 ? n : u; } catch { return u; } }

    public string Status()
    {
        if (InProgress)
        {
            var pct = TotalBytes > 0 ? $"{100.0 * BytesReceived / TotalBytes:0}% · " : "";
            return (Paused ? "Paused · " : "") + pct + Size(BytesReceived) + (TotalBytes > 0 ? " of " + Size(TotalBytes) : "");
        }
        if (Failed) return Error switch
        {
            "USER_CANCELED" => "Cancelled",
            "NETWORK_FAILED" or "NETWORK_TIMEOUT" or "NETWORK_DISCONNECTED" => "Failed: network problem",
            "SERVER_FAILED" or "SERVER_BAD_CONTENT" or "SERVER_FORBIDDEN" or "SERVER_UNAUTHORIZED" => "Failed: the website refused",
            "FILE_NO_SPACE" => "Failed: disk full",
            "FILE_ACCESS_DENIED" => "Failed: can't write the file",
            null or "" => "Stopped",
            _ => "Failed (" + Error!.ToLowerInvariant().Replace('_', ' ') + ")",
        };
        if (Done) return Size(TotalBytes > 0 ? TotalBytes : BytesReceived) + (!Exists ? " · file deleted or moved" : "");
        return State;
    }

    public static string Size(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : b >= 1 << 20 ? $"{b / (double)(1 << 20):0.0} MB" : b >= 1024 ? $"{b / 1024.0:0} KB" : $"{b} B";
}

public sealed class DownloadSettings
{
    public bool KeepHistory { get; set; } = true;
    public int HistoryLimit { get; set; } = 500;
    public bool NotifyFinished { get; set; } = true;
    /// <summary>Show saved logins under sign-in boxes in Chrome and Edge (needs the Password Wallet, unlocked).</summary>
    public bool SuggestPasswords { get; set; } = true;
    /// <summary>Offer to save a new login after signing in on a site.</summary>
    public bool OfferToSave { get; set; } = true;
}

/// <summary>Everything the browsers told us, newest first, merged by browser and id.</summary>
public sealed class DownloadStore
{
    public List<DownloadRecord> Items { get; set; } = new();

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Applies one message from a browser. Returns records that just finished (for a "Downloaded" toast).</summary>
    public List<DownloadRecord> Apply(string browser, string json, int limit)
    {
        var finished = new List<DownloadRecord>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
        switch (type)
        {
            case "snapshot":
                var seen = new HashSet<int>();
                foreach (var e in root.GetProperty("items").EnumerateArray()) { var r = Merge(browser, e, finished); seen.Add(r.Id); }
                // anything this browser no longer lists was cleared from its history: keep it, but marked
                foreach (var r in Items.Where(i => i.Browser == browser && !seen.Contains(i.Id))) r.Erased = true;
                break;
            case "item":
                Merge(browser, root.GetProperty("item"), finished);
                break;
            case "erased":
                var id = root.GetProperty("id").GetInt32();
                foreach (var r in Items.Where(i => i.Browser == browser && i.Id == id)) r.Erased = true;
                break;
        }
        Items = Items.OrderByDescending(i => i.Started).ThenByDescending(i => i.Id).Take(Math.Max(10, limit)).ToList();
        return finished;
    }

    DownloadRecord Merge(string browser, JsonElement e, List<DownloadRecord> finished)
    {
        var n = e.Deserialize<DownloadRecord>(Json) ?? new DownloadRecord();
        n.Browser = browser;
        var old = Items.FirstOrDefault(i => i.Key == n.Key && (i.StartTime == n.StartTime || i.Url == n.Url));
        if (old != null && old.State != "complete" && n.State == "complete") finished.Add(n);
        if (old != null) Items.Remove(old);
        // a browser reuses ids after its history is cleared: an old record with the same id but another start is a different download
        foreach (var stale in Items.Where(i => i.Key == n.Key)) { stale.Erased = true; stale.Id = -Math.Abs(stale.Id) - 1; }
        Items.Add(n);
        return n;
    }

    public void Remove(DownloadRecord r) => Items.Remove(r);
    public void ClearFinished() => Items.RemoveAll(i => !i.InProgress);
}

public sealed class DownloadsExtension : ILedgeExtension
{
    /// <summary>The id Chrome and Edge give the bundled browser extension (fixed by the "key" in its manifest.json).</summary>
    public const string BrowserExtensionId = "dekcamgfhdopngiacaajljpeibjlonhg";
    public const string HostName = "com.ledge.downloads";

    internal IExtensionContext Ctx = null!;
    internal IBrowserChannel Channel = null!;
    internal DownloadStore Store = new();
    internal DownloadSettings Settings = new();
    internal event Action? Changed;
    bool _dirty;
    int _ticks;
    public static DownloadsExtension? Instance { get; private set; }

    public void Start(IExtensionContext context)
    {
        Ctx = context; Instance = this;
        Settings = Ctx.LoadData<DownloadSettings>("settings");
        Store = Settings.KeepHistory ? Ctx.LoadData<DownloadStore>("history") : new DownloadStore();
        Channel = Ctx.OpenBrowserChannel(HostName, new[] { BrowserExtensionId }, "Ledge: shows your browser downloads");
        Channel.Connected += port =>
        {
            port.Message += m => OnMessage(port, m);
            port.Closed += () => Changed?.Invoke();
            Changed?.Invoke();
        };
        Ctx.AddTool(new DownloadsTool(this));
        Ctx.AddSettingsPage(SettingsPage);
        Ctx.Tick += () =>
        {
            if (_dirty && ++_ticks % 2 == 0) Save();
        };
    }

    public void Stop()
    {
        if (_dirty) Save();
        Channel?.Dispose();
        if (Instance == this) Instance = null;
    }

    void Save()
    {
        _dirty = false;
        if (Settings.KeepHistory) Ctx.SaveData("history", Store);
    }

    void OnMessage(IBrowserPort port, string json)
    {
        try
        {
            var type = JsonDocument.Parse(json).RootElement.TryGetProperty("type", out var tp) && tp.ValueKind == JsonValueKind.String ? tp.GetString() ?? "" : "";
            if (type.StartsWith("autofill-")) { Autofill(port, json); return; }
            if (type is "actions-list" or "action-run") { _ = RunAction(port, json); return; }
            if (json.Contains("\"type\":\"error\""))
            {
                var msg = JsonDocument.Parse(json).RootElement.TryGetProperty("message", out var m) ? m.GetString() : "";
                Ctx.Log($"{port.Browser} couldn't do that: {msg}");
                Ctx.Toast($"{port.Browser} couldn't do that: {msg}");
                return;
            }
            var finished = Store.Apply(port.Browser, json, Settings.HistoryLimit);
            _dirty = true;
            if (Settings.NotifyFinished) foreach (var f in finished) Ctx.Toast("Downloaded " + f.Name);
            Changed?.Invoke();
            Ctx.RefreshBar();
        }
        catch (Exception ex) { Ctx.LogError("download message", ex); }
    }

    // ---------------------------------------------------------------- actions (3.0, A5)

    /// <summary>
    /// "actions-list" → the actions Ledge offers now; "action-run" {id, text, url, pageUrl, pageTitle, extra} → runs one
    /// (started by the person from the companion's menu) and answers "action-result".
    /// </summary>
    async Task RunAction(IBrowserPort port, string json)
    {
        var m = JsonDocument.Parse(json).RootElement;
        string? Str(string n) => m.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var req = m.TryGetProperty("reqId", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetInt32() : 0;
        var bus = Ctx.GetService<IActionBus>();
        void Reply(object o) => port.Send(JsonSerializer.Serialize(o));
        if (bus == null) { Reply(new { type = "action-result", reqId = req, ok = false, message = "This Ledge can't run actions." }); return; }
        if (Str("type") == "actions-list")
        {
            Reply(new { type = "actions", reqId = req, items = bus.Actions.Select(a => new { id = a.Id, title = a.Title, accepts = a.Accepts }).ToArray() });
            return;
        }
        var extra = new Dictionary<string, string>();
        if (m.TryGetProperty("extra", out var ex) && ex.ValueKind == JsonValueKind.Object)
            foreach (var p in ex.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.String) extra[p.Name] = p.Value.GetString() ?? "";
        var id = Str("id") ?? "";
        Ctx.Log($"browser action {id} from {port.Browser}");
        var res = await bus.RunAsync(id, new ActionInput { Text = Str("text"), Url = Str("url"), PageUrl = Str("pageUrl"), PageTitle = Str("pageTitle"), Extra = extra });
        if (res.Message.Length > 0) Ctx.Toast(res.Message);
        Reply(new { type = "action-result", reqId = req, ok = res.Ok, message = res.Message, text = res.Text });
    }

    // ---------------------------------------------------------------- password suggestions (2.9)

    /// <summary>
    /// Requests from the companion's page script, passed on by its background worker. The page's origin is the one
    /// the browser reported for the tab (not what the page says). Passwords leave Ledge only for "autofill-fill", one
    /// login at a time, after the user picked it in the page.
    /// </summary>
    void Autofill(IBrowserPort port, string json)
    {
        var m = JsonDocument.Parse(json).RootElement;
        string Str(string n) => m.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var type = Str("type"); var req = m.TryGetProperty("reqId", out var r) ? r.GetInt32() : 0;
        var origin = Str("origin");
        var wallet = Ctx.GetService<IPasswordProvider>();
        void Reply(object o) => port.Send(JsonSerializer.Serialize(o));
        if (!Settings.SuggestPasswords || wallet == null)
        {
            Reply(new { type = "autofill-list", reqId = req, available = false, locked = false, items = Array.Empty<object>() });
            return;
        }
        switch (type)
        {
            case "autofill-query":
                Reply(new
                {
                    type = "autofill-list", reqId = req, available = true, locked = !wallet.IsUnlocked, offerSave = Settings.OfferToSave,
                    items = wallet.LoginsFor(origin).Select(h => new { id = h.Id, title = h.Title, username = h.Username, host = h.Host }).ToArray(),
                });
                break;
            case "autofill-fill":
                var sec = wallet.Secret(Str("id"));
                // only for a login that belongs to this page
                if (sec != null && wallet.LoginsFor(origin).Any(h => h.Id == Str("id")))
                    Reply(new { type = "autofill-secret", reqId = req, username = sec.Value.Username, password = sec.Value.Password });
                else Reply(new { type = "autofill-secret", reqId = req, error = "Not available" });
                break;
            case "autofill-save":
                if (!Settings.OfferToSave) { Reply(new { type = "autofill-saved", reqId = req, result = "Saving from the browser is off in Ledge." }); break; }
                var res = wallet.Save(origin, Str("username"), Str("password"));
                Ctx.Log("browser login save for " + origin + ": " + res);
                if (res is "added" or "updated") Ctx.Toast(res == "added" ? "Login saved to the Password Wallet." : "Password updated in the Password Wallet.");
                Reply(new { type = "autofill-saved", reqId = req, result = res });
                break;
            case "autofill-unlock":
                wallet.RequestUnlock();
                break;
        }
    }

    internal IBrowserPort? PortFor(DownloadRecord r) => Channel.Ports.FirstOrDefault(p => p.Browser == r.Browser);

    /// <summary>pause, resume, cancel, erase, download (retry). False when that browser isn't connected.</summary>
    internal bool Command(DownloadRecord r, string type)
    {
        var p = PortFor(r);
        if (p == null) { Ctx.Toast($"{r.Browser} isn't connected to Ledge right now."); return false; }
        Ctx.Log($"{type} {r.Browser} #{r.Id}");
        p.Send(type == "download" ? JsonSerializer.Serialize(new { type, url = r.Url }) : JsonSerializer.Serialize(new { type, id = r.Id }));
        return true;
    }

    internal void OpenFile(DownloadRecord r)
    {
        if (!File.Exists(r.Filename)) { Ctx.Toast("The file isn't there any more."); return; }
        Ctx.Open(r.Filename);
    }

    internal void ShowInFolder(DownloadRecord r)
    {
        if (OperatingSystem.IsWindows() && File.Exists(r.Filename))
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select," + r.Filename }, UseShellExecute = false });
        else if (Path.GetDirectoryName(r.Filename) is { Length: > 0 } d && Directory.Exists(d)) Ctx.Open(d);
        else Ctx.Toast("The folder isn't there any more.");
    }

    internal void Persist() { _dirty = true; Save(); Changed?.Invoke(); Ctx.RefreshBar(); }

    /// <summary>Writes the browser extension next to the data so "Load unpacked" can point at it.</summary>
    public string BrowserFolder()
    {
        var src = Path.Combine(Ctx.InstallFolder, "browser");
        var dest = Path.Combine(Ctx.DataFolder, "browser-extension");
        Directory.CreateDirectory(dest);
        foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(dest, Path.GetRelativePath(src, f));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(f, to, overwrite: true);
        }
        return dest;
    }

    Control SettingsPage()
    {
        CheckBox Check(string text, bool v, Action<bool> set)
        {
            var c = new CheckBox { Content = text, IsChecked = v };
            c.IsCheckedChanged += (_, _) => { set(c.IsChecked == true); Ctx.SaveData("settings", Settings); };
            return c;
        }
        var limit = new NumericUpDown { Minimum = 10, Maximum = 5000, Value = Settings.HistoryLimit, Increment = 50, FormatString = "0", Width = 140 };
        AutomationProperties.SetName(limit, "Download history limit");
        limit.ValueChanged += (_, _) => { if (limit.Value is { } v) { Settings.HistoryLimit = (int)v; Ctx.SaveData("settings", Settings); } };
        var clear = new Button { Content = "Clear download history" };
        clear.Click += (_, _) => { Store.Items.Clear(); Persist(); Ctx.Toast("Download history cleared."); };
        return new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Check("Keep a history of downloads (saved on this PC)", Settings.KeepHistory, v => Settings.KeepHistory = v),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = "Keep up to", VerticalAlignment = VerticalAlignment.Center }, limit, new TextBlock { Text = "downloads", VerticalAlignment = VerticalAlignment.Center } } },
                Check("Tell me when a download finishes", Settings.NotifyFinished, v => Settings.NotifyFinished = v),
                Check("Suggest saved passwords in Chrome and Edge (needs the Password Wallet, unlocked)", Settings.SuggestPasswords, v => Settings.SuggestPasswords = v),
                Check("Offer to save new logins to the Password Wallet", Settings.OfferToSave, v => Settings.OfferToSave = v),
                clear,
            },
        };
    }
}
