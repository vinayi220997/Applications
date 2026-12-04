using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ledge.Core;

// =====================================================================================================
//  AI Models: connections (cloud APIs, Ollama, LM Studio), local model files, task defaults.
//  Only models that were actually found (listed by a connection or read from a file) are shown.
//  Model files are only ever *read* for their headers; Ledge never runs them as code.
// =====================================================================================================

public enum ModelCategory { Text, ImageGeneration, ImageEditing, Audio, Video, Multimodal, Embedding, Other }
public enum ModelSource { Cloud, Ollama, LmStudio, LocalFile }
public enum ConnectionKind { OpenAiCompatible, Ollama, LmStudio }
public enum ComputeDevice { Auto, Cpu, Gpu }

/// <summary>The jobs in Ledge that a model can do. Each one really calls the chosen model.</summary>
public enum AiTask { Writing, SubjectDetection, ObjectRemoval }

/// <summary>What an ONNX model's inputs and outputs say it can do.</summary>
public enum OnnxKind { Unknown, Segmentation, Inpainting }

public sealed class AiConnection
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    public ConnectionKind Kind { get; set; }
    public string BaseUrl { get; set; } = "";
    /// <summary>The API key, encrypted for the current Windows user (DPAPI). Never stored in plain text.</summary>
    public string KeyProtected { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public DateTime? LastChecked { get; set; }
    public string LastError { get; set; } = "";

    [JsonIgnore] public ModelSource Source => Kind switch { ConnectionKind.Ollama => ModelSource.Ollama, ConnectionKind.LmStudio => ModelSource.LmStudio, _ => ModelSource.Cloud };
    [JsonIgnore] public bool NeedsKey => Kind == ConnectionKind.OpenAiCompatible;

    public static string DefaultUrl(ConnectionKind k) => k switch
    {
        ConnectionKind.Ollama => "http://localhost:11434",
        ConnectionKind.LmStudio => "http://localhost:1234",
        _ => "https://api.openai.com/v1",
    };

    /// <summary>The OpenAI-compatible chat address for this connection (Ollama and LM Studio both offer one).</summary>
    public string ChatUrl
    {
        get
        {
            var b = BaseUrl.Trim().TrimEnd('/');
            if (b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) return b;
            if (Kind != ConnectionKind.OpenAiCompatible && !b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) b += "/v1";
            return b + "/chat/completions";
        }
    }

    /// <summary>Base without a trailing chat path (for listing models).</summary>
    public string ApiBase
    {
        get
        {
            var b = BaseUrl.Trim().TrimEnd('/');
            if (b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) b = b[..^"/chat/completions".Length];
            return b;
        }
    }
}

public sealed class AiModel
{
    /// <summary>Stable id: "conn:&lt;connection id&gt;:&lt;model name&gt;" or "file:&lt;full path&gt;".</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public ModelCategory Category { get; set; }
    public ModelSource Source { get; set; }
    public string? ConnectionId { get; set; }
    public string? Path { get; set; }
    /// <summary>gguf, onnx, safetensors, or the format a server reports.</summary>
    public string Format { get; set; } = "";
    public long SizeBytes { get; set; }
    public List<string> Capabilities { get; set; } = new();
    public Dictionary<string, string> Details { get; set; } = new();
    /// <summary>Ledge (or the connected server) can use it.</summary>
    public bool Compatible { get; set; } = true;
    /// <summary>One plain sentence on what it can be used for, or why not.</summary>
    public string Note { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public OnnxKind OnnxKind { get; set; }
    public DateTime Added { get; set; } = DateTime.Now;

    /// <summary>Name to show: a server that lists models by file path (llama.cpp) shows just the file's name.</summary>
    [JsonIgnore] public string DisplayName => Name.Contains('/') && (Name.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) || Name.StartsWith('/')) || Name.Contains('\\')
        ? System.IO.Path.GetFileNameWithoutExtension(Name.Replace('\\', '/').Split('/').Last()) : Name;

    public static string ConnId(string connectionId, string name) => $"conn:{connectionId}:{name}";
    public static string FileId(string path) => "file:" + System.IO.Path.GetFullPath(path);

    public bool CanDo(AiTask t) => Enabled && Compatible && t switch
    {
        AiTask.Writing => Source != ModelSource.LocalFile && Category is ModelCategory.Text or ModelCategory.Multimodal,
        AiTask.SubjectDetection => Source == ModelSource.LocalFile && OnnxKind == OnnxKind.Segmentation,
        AiTask.ObjectRemoval => Source == ModelSource.LocalFile && OnnxKind == OnnxKind.Inpainting,
        _ => false,
    };
}

public sealed class AiModelsConfig
{
    public int Version { get; set; } = 1;
    public List<AiConnection> Connections { get; set; } = new();
    public List<AiModel> Models { get; set; } = new();
    /// <summary>AiTask name → model id, or "builtin" for Ledge's own offline method.</summary>
    public Dictionary<string, string> TaskDefaults { get; set; } = new();
    public string ModelsFolder { get; set; } = "";
    public List<string> ScanFolders { get; set; } = new();
    public bool CopyOnImport { get; set; }
    public ComputeDevice Device { get; set; } = ComputeDevice.Auto;
    public bool MigratedAiWriting { get; set; }
}

public static class AiTasks
{
    public const string BuiltIn = "builtin";

    public static string Title(AiTask t) => t switch
    {
        AiTask.Writing => "AI writing (text tools and selected-text actions)",
        AiTask.SubjectDetection => "Image editor › Background: detect subject",
        AiTask.ObjectRemoval => "Image editor › Magic Eraser",
        _ => t.ToString(),
    };

    public static bool HasBuiltIn(AiTask t) => t is AiTask.SubjectDetection or AiTask.ObjectRemoval;

    public static string BuiltInName(AiTask t) => t switch
    {
        AiTask.SubjectDetection => "Built-in (offline, colour and edges)",
        AiTask.ObjectRemoval => "Built-in (offline, content-aware fill)",
        _ => "None",
    };

    public static string CategoryName(ModelCategory c) => c switch
    {
        ModelCategory.ImageGeneration => "Image generation",
        ModelCategory.ImageEditing => "Image editing",
        _ => c.ToString(),
    };
}

/// <summary>Load / save models.json and answer "which model does this task use".</summary>
public sealed class AiModelStore
{
    readonly string _path;
    public AiModelsConfig Config { get; private set; }

    public AiModelStore(string? path = null)
    {
        _path = path ?? AppPaths.File("models.json");
        Config = JsonStore.Load<AiModelsConfig>(_path);
        Normalize();
    }

    public void Reload() { Config = JsonStore.Load<AiModelsConfig>(_path); Normalize(); }
    public void Save() { Normalize(); JsonStore.Save(_path, Config); }

    void Normalize()
    {
        Config.Connections ??= new(); Config.Models ??= new(); Config.TaskDefaults ??= new(); Config.ScanFolders ??= new();
        Config.ModelsFolder ??= "";
        foreach (var m in Config.Models) { m.Capabilities ??= new(); m.Details ??= new(); m.Note ??= ""; m.Format ??= ""; }
        // a model whose connection was removed goes too
        Config.Models.RemoveAll(m => m.ConnectionId != null && Config.Connections.All(c => c.Id != m.ConnectionId));
        Config.Models = Config.Models.GroupBy(m => m.Id).Select(g => g.First()).ToList();
    }

    public AiConnection? Connection(string? id) => Config.Connections.FirstOrDefault(c => c.Id == id);
    public AiModel? Model(string? id) => Config.Models.FirstOrDefault(m => m.Id == id);

    public IEnumerable<AiModel> Candidates(AiTask t) => Config.Models.Where(m => m.CanDo(t) && (m.ConnectionId == null || Connection(m.ConnectionId)?.Enabled == true));

    /// <summary>The model the task will use: the chosen one if still usable, else none (the built-in method or an error).</summary>
    public AiModel? ModelFor(AiTask t)
    {
        if (!Config.TaskDefaults.TryGetValue(t.ToString(), out var id) || id == AiTasks.BuiltIn) return null;
        var m = Model(id);
        return m != null && m.CanDo(t) && (m.ConnectionId == null || Connection(m.ConnectionId)?.Enabled == true) ? m : null;
    }

    public string? ChoiceFor(AiTask t) => Config.TaskDefaults.TryGetValue(t.ToString(), out var id) ? id : null;

    public void SetDefault(AiTask t, string? modelId)
    {
        if (string.IsNullOrEmpty(modelId)) Config.TaskDefaults.Remove(t.ToString());
        else Config.TaskDefaults[t.ToString()] = modelId;
    }

    /// <summary>Replaces a connection's models with what it just listed, keeping the user's Enabled choices.</summary>
    public void MergeConnectionModels(AiConnection c, IEnumerable<AiModel> found)
    {
        var old = Config.Models.Where(m => m.ConnectionId == c.Id).ToDictionary(m => m.Id);
        Config.Models.RemoveAll(m => m.ConnectionId == c.Id);
        foreach (var m in found)
        {
            if (old.TryGetValue(m.Id, out var o)) { m.Enabled = o.Enabled; m.Added = o.Added; }
            Config.Models.Add(m);
        }
    }

    public void AddOrUpdateFile(AiModel m)
    {
        var i = Config.Models.FindIndex(x => x.Id == m.Id);
        if (i >= 0) { m.Enabled = Config.Models[i].Enabled; m.Added = Config.Models[i].Added; Config.Models[i] = m; }
        else Config.Models.Add(m);
    }

    /// <summary>Moves the 2.2 "AI writing" endpoint, model and key into a connection (once). The key stays encrypted.</summary>
    public bool MigrateAiWriting(LedgeSettings s)
    {
        if (Config.MigratedAiWriting) return false;
        Config.MigratedAiWriting = true;
        if (string.IsNullOrEmpty(s.AiApiKeyProtected)) return true;
        var c = new AiConnection
        {
            Name = s.AiEndpoint.Contains("api.openai.com") ? "OpenAI" : "AI writing (from earlier settings)",
            Kind = ConnectionKind.OpenAiCompatible,
            BaseUrl = s.AiEndpoint,
            KeyProtected = s.AiApiKeyProtected,
        };
        c.BaseUrl = c.ApiBase;
        Config.Connections.Add(c);
        var m = ModelCatalog.FromApiId(c, s.AiModel);
        Config.Models.Add(m);
        SetDefault(AiTask.Writing, m.Id);
        s.AiApiKeyProtected = "";
        return true;
    }
}

/// <summary>Sorts a model name reported by an API into a category. Only used for models a server actually listed.</summary>
public static class ModelCatalog
{
    public static ModelCategory CategoryForApiId(string id)
    {
        var n = id.ToLowerInvariant();
        bool Has(params string[] k) => k.Any(n.Contains);
        if (Has("embed", "bge-", "e5-", "minilm", "nomic-embed")) return ModelCategory.Embedding;
        if (Has("whisper", "transcribe", "tts", "audio", "speech", "realtime")) return ModelCategory.Audio;
        if (Has("sora", "veo", "video")) return ModelCategory.Video;
        if (Has("dall-e", "gpt-image", "imagen", "stable-diffusion", "sdxl", "flux")) return ModelCategory.ImageGeneration;
        if (Has("moderation")) return ModelCategory.Other;
        if (Has("vision", "-vl", "llava", "gpt-4o", "gpt-4.1", "gpt-5", "claude", "gemini", "pixtral", "gemma3", "qwen2.5vl", "minicpm-v")) return ModelCategory.Multimodal;
        return ModelCategory.Text;
    }

    public static AiModel FromApiId(AiConnection c, string id, string ownedBy = "") => new()
    {
        Id = AiModel.ConnId(c.Id, id),
        Name = id,
        Category = CategoryForApiId(id),
        Source = c.Source,
        ConnectionId = c.Id,
        Format = c.Kind == ConnectionKind.OpenAiCompatible ? "API" : "",
        Details = string.IsNullOrEmpty(ownedBy) ? new() : new() { ["Owner"] = ownedBy },
        Capabilities = CategoryForApiId(id) switch
        {
            ModelCategory.Text => new() { "chat" },
            ModelCategory.Multimodal => new() { "chat", "vision" },
            ModelCategory.Embedding => new() { "embeddings" },
            _ => new(),
        },
        Note = NoteFor(CategoryForApiId(id), c.Source),
    };

    public static string NoteFor(ModelCategory cat, ModelSource src) => cat switch
    {
        ModelCategory.Text or ModelCategory.Multimodal => "Can be used for AI writing.",
        _ => "Listed by the connection. No Ledge feature uses this kind of model yet.",
    };

    public static ModelCategory FromCapabilities(IReadOnlyCollection<string> caps, string family)
    {
        if (caps.Contains("embedding")) return ModelCategory.Embedding;
        if (caps.Contains("vision")) return ModelCategory.Multimodal;
        if (caps.Contains("completion")) return ModelCategory.Text;
        return string.IsNullOrEmpty(family) ? ModelCategory.Text : CategoryForApiId(family);
    }
}

// =====================================================================================================
//  Talking to connections
// =====================================================================================================

public sealed class ModelDiscovery
{
    readonly HttpClient _http;
    public ModelDiscovery(HttpClient? http = null) => _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>Asks the connection which models it has. Throws with a readable message when it can't be reached.</summary>
    public async Task<List<AiModel>> ListAsync(AiConnection c, string key, CancellationToken ct = default)
    {
        try
        {
            return c.Kind switch
            {
                ConnectionKind.Ollama => await Ollama(c, ct),
                ConnectionKind.LmStudio => await LmStudio(c, ct),
                _ => await OpenAi(c, key, ct),
            };
        }
        catch (HttpRequestException ex)
        {
            var what = c.Kind switch { ConnectionKind.Ollama => "Ollama", ConnectionKind.LmStudio => "LM Studio's local server", _ => "the API" };
            throw new InvalidOperationException($"Couldn't reach {what} at {c.ApiBase}: {ex.Message}" +
                (c.Kind == ConnectionKind.Ollama ? " Is Ollama running?" : c.Kind == ConnectionKind.LmStudio ? " Start the server in LM Studio (Developer tab)." : ""));
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException($"{c.ApiBase} didn't answer in time.");
        }
    }

    async Task<string> Get(string url, string? key, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrEmpty(key)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException("The API key was refused (401). Check it and save it again.");
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"{(int)resp.StatusCode} {Short(body)}", null, resp.StatusCode);
        return body;
    }

    static string Short(string s) => s.Length > 200 ? s[..200] : s;

    async Task<List<AiModel>> OpenAi(AiConnection c, string key, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("Add the API key for this connection first.");
        var body = await Get(c.ApiBase + "/models", key, ct);
        using var doc = JsonDocument.Parse(body);
        var list = new List<AiModel>();
        foreach (var m in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            var id = m.GetProperty("id").GetString();
            if (string.IsNullOrEmpty(id)) continue;
            list.Add(ModelCatalog.FromApiId(c, id, m.TryGetProperty("owned_by", out var o) ? o.GetString() ?? "" : ""));
        }
        return list.OrderBy(m => m.Name).ToList();
    }

    async Task<List<AiModel>> Ollama(AiConnection c, CancellationToken ct)
    {
        var body = await Get(c.ApiBase + "/api/tags", null, ct);
        using var doc = JsonDocument.Parse(body);
        var list = new List<AiModel>();
        foreach (var m in doc.RootElement.GetProperty("models").EnumerateArray())
        {
            var name = m.GetProperty("name").GetString() ?? "";
            var details = new Dictionary<string, string>();
            string family = "";
            if (m.TryGetProperty("details", out var d))
            {
                foreach (var (k, label) in new[] { ("family", "Family"), ("parameter_size", "Parameters"), ("quantization_level", "Quantization"), ("format", "Format") })
                    if (d.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } sv) details[label] = sv;
                family = details.GetValueOrDefault("Family", "");
            }
            var caps = new List<string>();
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, c.ApiBase + "/api/show") { Content = new StringContent(JsonSerializer.Serialize(new { model = name }), Encoding.UTF8, "application/json") };
                using var resp = await _http.SendAsync(req, ct);
                if (resp.IsSuccessStatusCode)
                {
                    using var show = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                    if (show.RootElement.TryGetProperty("capabilities", out var ca) && ca.ValueKind == JsonValueKind.Array)
                        caps.AddRange(ca.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0));
                    if (show.RootElement.TryGetProperty("model_info", out var mi) && mi.ValueKind == JsonValueKind.Object)
                        foreach (var p in mi.EnumerateObject())
                            if (p.Name.EndsWith(".context_length") && p.Value.ValueKind == JsonValueKind.Number) details["Context"] = p.Value.GetInt64().ToString("N0") + " tokens";
                }
            }
            catch (Exception) when (!ct.IsCancellationRequested) { /* older Ollama: no capabilities, fall back to the family */ }
            var cat = ModelCatalog.FromCapabilities(caps, family.Length > 0 ? family : name);
            if (caps.Count == 0) caps.Add(cat == ModelCategory.Embedding ? "embedding" : "completion");
            list.Add(new AiModel
            {
                Id = AiModel.ConnId(c.Id, name), Name = name, Category = cat, Source = ModelSource.Ollama, ConnectionId = c.Id,
                Format = details.GetValueOrDefault("Format", "gguf"), SizeBytes = m.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number ? sz.GetInt64() : 0,
                Capabilities = caps, Details = details, Note = ModelCatalog.NoteFor(cat, ModelSource.Ollama) + " Runs in Ollama on this PC.",
            });
        }
        return list.OrderBy(m => m.Name).ToList();
    }

    async Task<List<AiModel>> LmStudio(AiConnection c, CancellationToken ct)
    {
        var b = c.ApiBase;
        if (b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) b = b[..^3];
        var list = new List<AiModel>();
        string body;
        try { body = await Get(b + "/api/v0/models", null, ct); }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // older LM Studio: only the OpenAI-compatible list
            body = await Get(b + "/v1/models", null, ct);
            using var d1 = JsonDocument.Parse(body);
            foreach (var m in d1.RootElement.GetProperty("data").EnumerateArray())
                if (m.GetProperty("id").GetString() is { Length: > 0 } id)
                {
                    var am = ModelCatalog.FromApiId(c, id); am.Note += " Runs in LM Studio on this PC.";
                    list.Add(am);
                }
            return list;
        }
        using var doc = JsonDocument.Parse(body);
        foreach (var m in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            var id = m.GetProperty("id").GetString() ?? "";
            if (id.Length == 0) continue;
            string S(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var type = S("type");
            var cat = type switch { "embeddings" => ModelCategory.Embedding, "vlm" => ModelCategory.Multimodal, "llm" => ModelCategory.Text, _ => ModelCatalog.CategoryForApiId(id) };
            var details = new Dictionary<string, string>();
            if (S("arch") is { Length: > 0 } a) details["Architecture"] = a;
            if (S("quantization") is { Length: > 0 } q) details["Quantization"] = q;
            if (S("publisher") is { Length: > 0 } p) details["Publisher"] = p;
            if (S("state") is { Length: > 0 } st) details["State"] = st == "loaded" ? "Loaded" : "Not loaded (LM Studio loads it on first use)";
            if (m.TryGetProperty("max_context_length", out var mc) && mc.ValueKind == JsonValueKind.Number) details["Context"] = mc.GetInt64().ToString("N0") + " tokens";
            list.Add(new AiModel
            {
                Id = AiModel.ConnId(c.Id, id), Name = id, Category = cat, Source = ModelSource.LmStudio, ConnectionId = c.Id,
                Format = S("compatibility_type"), Details = details,
                Capabilities = cat switch { ModelCategory.Embedding => new() { "embeddings" }, ModelCategory.Multimodal => new() { "chat", "vision" }, _ => new() { "chat" } },
                Note = ModelCatalog.NoteFor(cat, ModelSource.LmStudio) + " Runs in LM Studio on this PC.",
            });
        }
        return list.OrderBy(m => m.Name).ToList();
    }
}

/// <summary>Hands a GGUF file (or a Safetensors model folder) to Ollama so it can run there:
/// uploads the files as blobs (skipped when Ollama already has them) and creates the model.</summary>
public sealed class OllamaImporter
{
    readonly HttpClient _http;
    public OllamaImporter(HttpClient? http = null) => _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

    public static string SafeName(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s.ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.' ? ch : '-');
        var r = sb.ToString().Trim('-', '.');
        return r.Length == 0 ? "imported-model" : r;
    }

    /// <summary>The files Ollama needs: the GGUF itself, or the Safetensors model folder's weights, config and tokenizer.</summary>
    public static List<string> FilesFor(AiModel m)
    {
        if (m.Path == null) return new();
        if (m.Format == "gguf") return new() { m.Path };
        var dir = Directory.Exists(m.Path) ? m.Path : System.IO.Path.GetDirectoryName(m.Path)!;
        return Directory.EnumerateFiles(dir).Where(f =>
        {
            var n = System.IO.Path.GetFileName(f).ToLowerInvariant();
            return n.EndsWith(".safetensors") || n.EndsWith(".json") || n == "tokenizer.model";
        }).OrderBy(f => f).ToList();
    }

    public async Task<string> ImportAsync(string baseUrl, AiModel m, string name, IProgress<(string Step, double Fraction)>? progress = null, CancellationToken ct = default)
    {
        var b = baseUrl.TrimEnd('/');
        var files = FilesFor(m);
        if (files.Count == 0) throw new InvalidOperationException("No model files found to import.");
        var map = new Dictionary<string, string>();
        long total = files.Sum(f => new FileInfo(f).Length), done = 0;
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            var fn = System.IO.Path.GetFileName(f);
            progress?.Report(($"Checking {fn}", total == 0 ? 0 : (double)done / total));
            string digest;
            await using (var fs = File.OpenRead(f)) digest = "sha256:" + Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
            using (var head = new HttpRequestMessage(HttpMethod.Head, $"{b}/api/blobs/{digest}"))
            using (var hr = await _http.SendAsync(head, ct))
            {
                if (hr.StatusCode != HttpStatusCode.OK)
                {
                    progress?.Report(($"Sending {fn} to Ollama", total == 0 ? 0 : (double)done / total));
                    await using var up = File.OpenRead(f);
                    using var content = new StreamContent(up);
                    using var resp = await _http.PostAsync($"{b}/api/blobs/{digest}", content, ct);
                    if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"Ollama refused {fn}: {(int)resp.StatusCode} {await resp.Content.ReadAsStringAsync(ct)}");
                }
            }
            done += new FileInfo(f).Length;
            map[fn] = digest;
        }
        progress?.Report(("Creating the model in Ollama", 1));
        var body = JsonSerializer.Serialize(new { model = name, files = map, stream = false });
        using var create = await _http.PostAsync($"{b}/api/create", new StringContent(body, Encoding.UTF8, "application/json"), ct);
        var text = await create.Content.ReadAsStringAsync(ct);
        if (!create.IsSuccessStatusCode) throw new InvalidOperationException($"Ollama couldn't create the model ({(int)create.StatusCode}): {(text.Length > 300 ? text[..300] : text)}");
        return name;
    }
}
