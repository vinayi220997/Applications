using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ledge.Core;

public sealed class MeetingState
{
    public bool IsInMeeting, IsMuted, IsVideoOn, IsHandRaised, IsRecordingOn, IsBackgroundBlurred, IsSharing;
    public bool CanToggleMute, CanToggleVideo, CanToggleHand, CanLeave, CanReact, CanToggleBlur, CanPair;
}

/// <summary>
/// Client for Microsoft Teams' documented "third-party app API" (Teams settings → Privacy → Manage API).
/// Teams listens on ws://localhost:8124 and hands out a pairing token the first time a paired action is approved.
/// </summary>
public sealed class TeamsClient : IAsyncDisposable
{
    public const int Port = 8124;
    readonly Func<string> _getToken;
    readonly Action<string> _saveToken;
    ClientWebSocket? _ws;
    CancellationTokenSource? _cts;
    int _requestId;

    public MeetingState State { get; private set; } = new();
    public bool Connected => _ws?.State == WebSocketState.Open;
    public event Action? StateChanged;

    public TeamsClient(Func<string> getToken, Action<string> saveToken) { _getToken = getToken; _saveToken = saveToken; }

    public static Uri BuildUri(string token, string version) =>
        new($"ws://localhost:{Port}?token={Uri.EscapeDataString(token)}&protocol-version=2.0.0&manufacturer=Ledge&device=PC&app=Ledge&app-version={Uri.EscapeDataString(version)}");

    /// <summary>Keeps a connection open, reconnecting every 5 seconds while Teams isn't reachable.</summary>
    public void Start(string version)
    {
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    _ws = new ClientWebSocket();
                    await _ws.ConnectAsync(BuildUri(_getToken(), version), ct);
                    await ReceiveLoop(_ws, ct);
                }
                catch (Exception) when (!ct.IsCancellationRequested) { }
                if (State.IsInMeeting) { State = new MeetingState(); StateChanged?.Invoke(); }
                try { await Task.Delay(5000, ct); } catch { }
            }
        }, ct);
    }

    async Task ReceiveLoop(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        var sb = new StringBuilder();
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            var r = await ws.ReceiveAsync(buffer, ct);
            if (r.MessageType == WebSocketMessageType.Close) break;
            sb.Append(Encoding.UTF8.GetString(buffer, 0, r.Count));
            if (!r.EndOfMessage) continue;
            HandleMessage(sb.ToString());
            sb.Clear();
        }
    }

    static JsonNode? Prop(JsonNode? n, string name) =>
        n is JsonObject o ? o.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value : null;

    static bool Flag(JsonNode? n, string name) => Prop(n, name) is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    /// <summary>Applies one message from Teams. Public for tests.</summary>
    public void HandleMessage(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); } catch { return; }
        if (Prop(root, "tokenRefresh") is JsonValue tv && tv.TryGetValue<string>(out var token) && !string.IsNullOrEmpty(token))
            _saveToken(token);
        var update = Prop(root, "meetingUpdate");
        if (update == null) return;
        var s = Prop(update, "meetingState");
        var p = Prop(update, "meetingPermissions");
        State = new MeetingState
        {
            IsInMeeting = Flag(s, "isInMeeting"), IsMuted = Flag(s, "isMuted"), IsVideoOn = Flag(s, "isVideoOn"), IsHandRaised = Flag(s, "isHandRaised"),
            IsRecordingOn = Flag(s, "isRecordingOn"), IsBackgroundBlurred = Flag(s, "isBackgroundBlurred"), IsSharing = Flag(s, "isSharing"),
            CanToggleMute = Flag(p, "canToggleMute"), CanToggleVideo = Flag(p, "canToggleVideo"), CanToggleHand = Flag(p, "canToggleHand"),
            CanLeave = Flag(p, "canLeave"), CanReact = Flag(p, "canReact"), CanToggleBlur = Flag(p, "canToggleBlur"), CanPair = Flag(p, "canPair"),
        };
        StateChanged?.Invoke();
    }

    public static string BuildRequest(string action, int requestId, object? parameters = null) =>
        JsonSerializer.Serialize(new Dictionary<string, object?> { ["action"] = action, ["parameters"] = parameters ?? new { }, ["requestId"] = requestId });

    /// <summary>Actions: toggle-mute, toggle-video, toggle-hand, leave-call, toggle-background-blur, send-reaction (type=like/love/applause/laugh/wow).</summary>
    public async Task<bool> SendAsync(string action, object? parameters = null)
    {
        var ws = _ws;
        if (ws?.State != WebSocketState.Open) return false;
        var bytes = Encoding.UTF8.GetBytes(BuildRequest(action, Interlocked.Increment(ref _requestId), parameters));
        await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        _cts?.Cancel();
        if (_ws is { State: WebSocketState.Open })
            try { await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); } catch { }
        _ws?.Dispose();
    }
}

/// <summary>Optional AI text actions against any OpenAI-compatible chat-completions endpoint, using the user's own key.</summary>
public sealed class AiClient
{
    public static readonly Dictionary<string, string> Prompts = new()
    {
        ["Fix grammar"] = "Fix spelling and grammar. Keep the meaning, tone and language. Reply with the corrected text only.",
        ["Rewrite"] = "Rewrite the text to be clearer. Keep the language. Reply with the rewritten text only.",
        ["Summarize"] = "Summarize the text in a few sentences. Reply with the summary only.",
        ["Make formal"] = "Rewrite the text in a formal, professional tone. Reply with the rewritten text only.",
        ["Make casual"] = "Rewrite the text in a friendly, casual tone. Reply with the rewritten text only.",
        ["Translate to English"] = "Translate the text to English. Reply with the translation only.",
    };

    readonly HttpClient _http;
    public AiClient(HttpClient? http = null) => _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

    public static string BuildBody(string model, string instruction, string text) => JsonSerializer.Serialize(new
    {
        model,
        temperature = 0.3,
        messages = new object[] { new { role = "system", content = instruction }, new { role = "user", content = text } },
    });

    public async Task<string> RunAsync(string endpoint, string apiKey, string model, string instruction, string text, CancellationToken ct = default, bool requireKey = true)
    {
        if (requireKey && string.IsNullOrWhiteSpace(apiKey)) throw new InvalidOperationException("Add the API key for this connection in Settings › AI Models first.");
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new StringContent(BuildBody(model, instruction, text), Encoding.UTF8, "application/json") };
        if (!string.IsNullOrWhiteSpace(apiKey)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"AI request failed ({(int)resp.StatusCode}): {(body.Length > 300 ? body[..300] : body)}");
        return ParseReply(body);
    }

    public static string ParseReply(string body)
    {
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim() ?? "";
    }
}
