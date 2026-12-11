using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Ledge.Core;

/// <summary>A backup file in Google Drive.</summary>
public sealed record DriveFile(string Id, string Name, long Size, DateTime Created);

/// <summary>
/// Google Drive for backups (2.9). Signing in uses Google's flow for desktop apps: the browser opens Google's page, the
/// user agrees, Google sends a one-time code to a local address Ledge listens on (127.0.0.1), and Ledge swaps it for
/// tokens (PKCE). The scope is drive.file: Ledge sees only the files it made itself, nothing else in the Drive.
/// The OAuth client id comes from the user's own Google Cloud project (see the guide), and the refresh token is kept
/// protected for the Windows user (DPAPI) by the caller.
/// Restoring from a share link needs no sign-in: the file must be shared as "Anyone with the link".
/// </summary>
public sealed class GoogleDrive
{
    public const string Scope = "https://www.googleapis.com/auth/drive.file";
    public const string FolderName = "Ledge backups";
    readonly HttpClient _http;
    public string ClientId { get; }
    public string ClientSecret { get; }
    public string? RefreshToken { get; private set; }
    string? _access; DateTime _accessUntil;

    public GoogleDrive(HttpClient http, string clientId, string clientSecret, string? refreshToken)
    {
        _http = http; ClientId = clientId.Trim(); ClientSecret = clientSecret.Trim(); RefreshToken = refreshToken;
    }

    public bool SignedIn => !string.IsNullOrEmpty(RefreshToken);

    // ------------------------------------------------------------------ sign in

    /// <summary>The sign-in page address for a code challenge and the local redirect.</summary>
    public string AuthUrl(string redirect, string challenge, string state) =>
        "https://accounts.google.com/o/oauth2/v2/auth?" + Query(new()
        {
            ["client_id"] = ClientId, ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = Scope,
            ["code_challenge"] = challenge, ["code_challenge_method"] = "S256", ["access_type"] = "offline",
            ["prompt"] = "consent", ["state"] = state,
        });

    public static (string Verifier, string Challenge) Pkce()
    {
        var verifier = B64Url(RandomNumberGenerator.GetBytes(48));
        var challenge = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return (verifier, challenge);
    }

    /// <summary>Runs the whole sign-in: opens the browser (through <paramref name="openBrowser"/>) and waits up to 5 minutes.</summary>
    public async Task SignInAsync(Action<string> openBrowser, CancellationToken ct = default)
    {
        if (ClientId.Length == 0) throw new InvalidOperationException("Paste your Google OAuth client id first (see the guide).");
        var port = FreePort();
        var redirect = $"http://127.0.0.1:{port}/";
        using var listener = new HttpListener();
        listener.Prefixes.Add(redirect);
        listener.Start();
        var (verifier, challenge) = Pkce();
        var state = B64Url(RandomNumberGenerator.GetBytes(16));
        openBrowser(AuthUrl(redirect, challenge, state));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var ctxTask = listener.GetContextAsync();
        var done = await Task.WhenAny(ctxTask, Task.Delay(Timeout.Infinite, timeout.Token)).ConfigureAwait(false);
        if (done != ctxTask) throw new TimeoutException("Google sign-in wasn't finished within 5 minutes.");
        var ctx = await ctxTask.ConfigureAwait(false);
        var q = ctx.Request.QueryString;
        var page = Encoding.UTF8.GetBytes("<html><body style='font-family:sans-serif'><h3>Ledge: you can close this tab.</h3></body></html>");
        ctx.Response.ContentType = "text/html; charset=utf-8"; ctx.Response.OutputStream.Write(page); ctx.Response.Close();
        if (q["state"] != state) throw new InvalidOperationException("The sign-in answer didn't match (state). Try again.");
        if (q["error"] is { } err) throw new InvalidOperationException("Google said: " + err);
        var code = q["code"] ?? throw new InvalidOperationException("Google didn't send a sign-in code.");
        await ExchangeCodeAsync(code, verifier, redirect, ct).ConfigureAwait(false);
    }

    static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p;
    }

    public async Task ExchangeCodeAsync(string code, string verifier, string redirect, CancellationToken ct = default)
    {
        var j = await PostForm("https://oauth2.googleapis.com/token", new()
        {
            ["client_id"] = ClientId, ["client_secret"] = ClientSecret, ["code"] = code, ["code_verifier"] = verifier,
            ["grant_type"] = "authorization_code", ["redirect_uri"] = redirect,
        }, ct).ConfigureAwait(false);
        RefreshToken = (string?)j["refresh_token"] ?? RefreshToken ?? throw new InvalidOperationException("Google didn't give a refresh token.");
        SetAccess(j);
    }

    void SetAccess(JsonNode j)
    {
        _access = (string?)j["access_token"] ?? throw new InvalidOperationException("Google didn't give an access token.");
        _accessUntil = DateTime.UtcNow.AddSeconds(((int?)j["expires_in"] ?? 3600) - 60);
    }

    async Task<string> AccessAsync(CancellationToken ct)
    {
        if (_access != null && DateTime.UtcNow < _accessUntil) return _access;
        if (!SignedIn) throw new InvalidOperationException("Sign in to Google first.");
        var j = await PostForm("https://oauth2.googleapis.com/token", new()
        {
            ["client_id"] = ClientId, ["client_secret"] = ClientSecret, ["refresh_token"] = RefreshToken!, ["grant_type"] = "refresh_token",
        }, ct).ConfigureAwait(false);
        SetAccess(j);
        return _access!;
    }

    public void SignOut() { RefreshToken = null; _access = null; }

    // ------------------------------------------------------------------ files

    async Task<string> FolderIdAsync(CancellationToken ct)
    {
        var q = Uri.EscapeDataString($"name = '{FolderName}' and mimeType = 'application/vnd.google-apps.folder' and trashed = false");
        var j = await Get($"https://www.googleapis.com/drive/v3/files?q={q}&fields=files(id)&spaces=drive", ct).ConfigureAwait(false);
        if (j["files"] is JsonArray a && a.Count > 0) return (string)a[0]!["id"]!;
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/drive/v3/files?fields=id")
        { Content = new StringContent(JsonSerializer.Serialize(new { name = FolderName, mimeType = "application/vnd.google-apps.folder" }), Encoding.UTF8, "application/json") };
        return (string)(await Send(req, ct).ConfigureAwait(false))["id"]!;
    }

    /// <summary>Uploads a backup file into the "Ledge backups" folder.</summary>
    public async Task<DriveFile> UploadAsync(string path, CancellationToken ct = default)
    {
        var folder = await FolderIdAsync(ct).ConfigureAwait(false);
        var meta = JsonSerializer.Serialize(new { name = Path.GetFileName(path), parents = new[] { folder }, appProperties = new Dictionary<string, string> { ["ledge"] = "backup" } });
        var content = new MultipartContent("related");
        content.Add(new StringContent(meta, Encoding.UTF8, "application/json"));
        var file = new ByteArrayContent(await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(file);
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/upload/drive/v3/files?uploadType=multipart&fields=id,name,size,createdTime") { Content = content };
        return ToFile(await Send(req, ct).ConfigureAwait(false));
    }

    /// <summary>The backups Ledge uploaded (newest first).</summary>
    public async Task<List<DriveFile>> ListAsync(CancellationToken ct = default)
    {
        var q = Uri.EscapeDataString("appProperties has { key='ledge' and value='backup' } and trashed = false");
        var j = await Get($"https://www.googleapis.com/drive/v3/files?q={q}&orderBy=createdTime desc&fields=files(id,name,size,createdTime)&spaces=drive", ct).ConfigureAwait(false);
        return (j["files"] as JsonArray ?? new JsonArray()).Select(x => ToFile(x!)).ToList();
    }

    public async Task DownloadAsync(string fileId, string to, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://www.googleapis.com/drive/v3/files/{Uri.EscapeDataString(fileId)}?alt=media");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessAsync(ct).ConfigureAwait(false));
        using var r = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!r.IsSuccessStatusCode) throw new HttpRequestException(await Problem(r).ConfigureAwait(false));
        await using var fs = File.Create(to);
        await r.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
    }

    /// <summary>The file id in a Drive share link (…/file/d/&lt;id&gt;/…, ?id=&lt;id&gt;, or the id itself).</summary>
    public static string? FileIdFromLink(string link)
    {
        link = link.Trim();
        var m = Regex.Match(link, @"/(?:file/)?d/([A-Za-z0-9_-]{20,})");
        if (m.Success) return m.Groups[1].Value;
        m = Regex.Match(link, @"[?&]id=([A-Za-z0-9_-]{20,})");
        if (m.Success) return m.Groups[1].Value;
        return Regex.IsMatch(link, @"^[A-Za-z0-9_-]{20,}$") ? link : null;
    }

    /// <summary>Downloads a file shared as "Anyone with the link" (no sign-in).</summary>
    public static async Task DownloadSharedAsync(HttpClient http, string link, string to, CancellationToken ct = default)
    {
        var id = FileIdFromLink(link) ?? throw new ArgumentException("That doesn't look like a Google Drive file link. Use Share › Copy link on the backup file (not the folder).");
        var url = $"https://drive.usercontent.google.com/download?id={id}&export=download&confirm=t";
        using var r = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            throw new HttpRequestException("Google Drive didn't give the file. Share it as \"Anyone with the link\" (Viewer or Editor) and try again.");
        r.EnsureSuccessStatusCode();
        if (r.Content.Headers.ContentType?.MediaType == "text/html")
            throw new HttpRequestException("Google Drive showed a page instead of the file. Check that the link is to the backup file and that it's shared as \"Anyone with the link\".");
        await using var fs = File.Create(to);
        await r.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ http

    static DriveFile ToFile(JsonNode j) => new((string)j["id"]!, (string?)j["name"] ?? "", long.TryParse((string?)j["size"], out var s) ? s : 0,
        DateTime.TryParse((string?)j["createdTime"], null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var c) ? c : DateTime.MinValue);

    async Task<JsonNode> Get(string url, CancellationToken ct) { using var req = new HttpRequestMessage(HttpMethod.Get, url); return await Send(req, ct).ConfigureAwait(false); }

    async Task<JsonNode> Send(HttpRequestMessage req, CancellationToken ct)
    {
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessAsync(ct).ConfigureAwait(false));
        using var r = await _http.SendAsync(req, ct).ConfigureAwait(false);
        if (!r.IsSuccessStatusCode) throw new HttpRequestException(await Problem(r).ConfigureAwait(false));
        return JsonNode.Parse(await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false)) ?? new JsonObject();
    }

    async Task<JsonNode> PostForm(string url, Dictionary<string, string> form, CancellationToken ct)
    {
        using var r = await _http.PostAsync(url, new FormUrlEncodedContent(form), ct).ConfigureAwait(false);
        var body = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!r.IsSuccessStatusCode)
        {
            var e = TryParse(body);
            throw new HttpRequestException($"Google sign-in failed: {(string?)e?["error_description"] ?? (string?)e?["error"] ?? r.StatusCode.ToString()}");
        }
        return JsonNode.Parse(body)!;
    }

    static JsonNode? TryParse(string s) { try { return JsonNode.Parse(s); } catch { return null; } }

    static async Task<string> Problem(HttpResponseMessage r)
    {
        var e = TryParse(await r.Content.ReadAsStringAsync().ConfigureAwait(false));
        return $"Google Drive: {(string?)e?["error"]?["message"] ?? r.StatusCode.ToString()}";
    }

    static string Query(Dictionary<string, string> d) => string.Join("&", d.Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value)));
    static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
