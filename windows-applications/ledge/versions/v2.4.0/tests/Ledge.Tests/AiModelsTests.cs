using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ledge.Core;
using SkiaSharp;

namespace Ledge.Tests;

public class LocalModelFileTests : TempDirTest
{
    static string Model(string name) => Path.Combine(AppContext.BaseDirectory, "Models", name);

    // ---------------------------------------------------------------- ONNX headers (real models from PaddleOCR and Silero)

    [Fact]
    public void Onnx_RealPaddleDetector_ReadAsPictureToMask()
    {
        var m = LocalModels.Inspect(Model("ch_PP-OCRv3_det_infer.onnx"));
        Assert.Equal("onnx", m.Format);
        Assert.Equal(OnnxKind.Segmentation, m.OnnxKind);
        Assert.Equal(ModelCategory.ImageEditing, m.Category);
        Assert.True(m.Compatible);
        Assert.Contains("PaddlePaddle", m.Details["Made with"]);
        Assert.Equal("12", m.Details["Opset"]);
        Assert.Contains("x float[", m.Details["Inputs"]);
        Assert.True(m.CanDo(AiTask.SubjectDetection));
        Assert.False(m.CanDo(AiTask.ObjectRemoval));
        Assert.False(m.CanDo(AiTask.Writing));
        Assert.Equal(2_432_880, m.SizeBytes);
    }

    [Fact]
    public void Onnx_RealSileroVad_IsAudio_NotUsableForATask()
    {
        var m = LocalModels.Inspect(Model("silero_vad.onnx"));
        Assert.Equal(ModelCategory.Audio, m.Category);
        Assert.Equal(OnnxKind.Unknown, m.OnnxKind);
        Assert.All(Enum.GetValues<AiTask>(), t => Assert.False(m.CanDo(t)));
        Assert.Contains("no Ledge feature", m.Note);
    }

    [Fact]
    public void Onnx_RealClassifier_IsOther()
    {
        var info = LocalModels.ReadOnnx(Model("ch_ppocr_mobile_v2.0_cls_infer.onnx"));
        Assert.Single(info.RealInputs);
        Assert.Equal(new long[] { -1, 2 }, info.Outputs[0].Dims);
        Assert.Equal(OnnxKind.Unknown, LocalModels.Classify(info));
    }

    [Fact]
    public void Onnx_TestInpaintModel_IsInpainting()
    {
        var m = LocalModels.Inspect(Model("test_lama_meanfill.onnx"));
        Assert.Equal(OnnxKind.Inpainting, m.OnnxKind);
        Assert.True(m.CanDo(AiTask.ObjectRemoval));
    }

    [Fact]
    public void Onnx_NotAModel_Throws()
    {
        File.WriteAllText(P("fake.onnx"), "hello, this is not protobuf at all");
        Assert.ThrowsAny<Exception>(() => LocalModels.Inspect(P("fake.onnx")));
    }

    // ---------------------------------------------------------------- GGUF

    static void WriteGguf(string path, string arch, string name, uint ctx, uint fileType, int tokens)
    {
        using var w = new BinaryWriter(File.Create(path));
        void S(string s) { var b = Encoding.UTF8.GetBytes(s); w.Write((ulong)b.Length); w.Write(b); }
        w.Write(0x46554747u); w.Write(3u); w.Write(291UL); w.Write(6UL);
        S("general.architecture"); w.Write(8u); S(arch);
        S("general.name"); w.Write(8u); S(name);
        S(arch + ".context_length"); w.Write(4u); w.Write(ctx);
        S("tokenizer.ggml.tokens"); w.Write(9u); w.Write(8u); w.Write((ulong)tokens); for (var i = 0; i < tokens; i++) S("tok" + i);
        S("tokenizer.ggml.scores"); w.Write(9u); w.Write(6u); w.Write((ulong)tokens); for (var i = 0; i < tokens; i++) w.Write(0.5f);
        S("general.file_type"); w.Write(4u); w.Write(fileType);
        w.Write(new byte[4096]);
    }

    [Fact]
    public void Gguf_HeaderRead_SkipsArrays()
    {
        WriteGguf(P("tiny.gguf"), "llama", "Tiny Llama 1B", 2048, 15, 5000);
        var m = LocalModels.Inspect(P("tiny.gguf"));
        Assert.Equal("Tiny Llama 1B", m.Name);
        Assert.Equal("llama", m.Details["Architecture"]);
        Assert.Equal("Q4_K_M", m.Details["Quantization"]);
        Assert.Equal("2,048 tokens", m.Details["Context"]);
        Assert.Equal("291", m.Details["Tensors"]);
        Assert.Equal(ModelCategory.Text, m.Category);
        Assert.False(m.Compatible);                  // runs in Ollama / LM Studio, not in Ledge
        Assert.Contains("Ollama", m.Note);
        Assert.False(m.CanDo(AiTask.Writing));
    }

    [Fact]
    public void Gguf_EmbeddingAndProjector_Categories()
    {
        WriteGguf(P("e.gguf"), "nomic-bert", "Nomic Embed", 8192, 1, 3);
        WriteGguf(P("p.gguf"), "clip", "mmproj", 0, 1, 3);
        Assert.Equal(ModelCategory.Embedding, LocalModels.Inspect(P("e.gguf")).Category);
        Assert.Contains("vision projector", LocalModels.Inspect(P("p.gguf")).Note);
    }

    [Fact]
    public void Gguf_WrongMagic_Throws()
    {
        File.WriteAllBytes(P("bad.gguf"), new byte[64]);
        Assert.Throws<InvalidDataException>(() => LocalModels.Inspect(P("bad.gguf")));
    }

    // ---------------------------------------------------------------- Safetensors

    static void WriteSafetensors(string path, object header)
    {
        var json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(header));
        using var w = new BinaryWriter(File.Create(path));
        w.Write((ulong)json.Length); w.Write(json); w.Write(new byte[64]);
    }

    [Fact]
    public void Safetensors_ShardsAndConfig()
    {
        var dir = Directory.CreateDirectory(P("Llama-mini")).FullName;
        File.WriteAllText(Path.Combine(dir, "config.json"), "{\"architectures\":[\"LlamaForCausalLM\"],\"model_type\":\"llama\"}");
        WriteSafetensors(Path.Combine(dir, "model-00001-of-00002.safetensors"), new Dictionary<string, object>
        {
            ["__metadata__"] = new Dictionary<string, string> { ["format"] = "pt" },
            ["a"] = new { dtype = "BF16", shape = new[] { 1000, 1000 }, data_offsets = new[] { 0, 0 } },
        });
        WriteSafetensors(Path.Combine(dir, "model-00002-of-00002.safetensors"), new Dictionary<string, object>
        {
            ["b"] = new { dtype = "BF16", shape = new[] { 500, 1000 }, data_offsets = new[] { 0, 0 } },
        });
        var m = LocalModels.Inspect(Path.Combine(dir, "model-00001-of-00002.safetensors"));
        Assert.Equal("Llama-mini", m.Name);
        Assert.Equal("1.5M", m.Details["Parameters"]);
        Assert.Equal("2 parts", m.Details["Files"]);
        Assert.Equal("BF16", m.Details["Precision"]);
        Assert.Equal(ModelCategory.Text, m.Category);
        Assert.Contains("Add to Ollama", m.Note);
        Assert.Equal(dir, m.Path);

        // the scan lists the split model once
        var scan = LocalModels.Scan(Dir);
        Assert.Single(scan.Models);
        Assert.Equal(1, scan.SkippedParts);
    }

    [Fact]
    public void Scan_FindsEveryFormat_SkipsPickles_KeepsGoingOnBadFiles()
    {
        var sub = Directory.CreateDirectory(P("a/b")).FullName;
        File.Copy(Model("silero_vad.onnx"), Path.Combine(sub, "vad.onnx"));
        WriteGguf(P("chat.gguf"), "qwen2", "Qwen", 32768, 7, 2);
        File.WriteAllBytes(P("weights.pt"), new byte[2_000_000]);
        File.WriteAllText(P("broken.onnx"), "nope");
        File.WriteAllText(P("notes.txt"), "x");
        var r = LocalModels.Scan(Dir);
        Assert.Equal(2, r.Models.Count);
        Assert.Contains(r.Models, m => m.Format == "gguf" && m.Details["Quantization"] == "Q8_0");
        Assert.Contains(r.Models, m => m.Format == "onnx" && m.Category == ModelCategory.Audio);
        Assert.Equal(1, r.SkippedUnsafe);
        Assert.Single(r.Failed);
        Assert.Throws<InvalidOperationException>(() => LocalModels.Inspect(P("weights.pt")));
    }

    [Fact]
    public void CopyInto_CopiesFileAndExternalWeights()
    {
        File.Copy(Model("test_lama_meanfill.onnx"), P("m.onnx"));
        File.WriteAllBytes(P("m.onnx_data"), new byte[10]);
        var dest = LocalModels.CopyInto(P("store"), P("m.onnx"));
        Assert.True(File.Exists(dest));
        Assert.True(File.Exists(dest + "_data"));
        Assert.Equal(OnnxKind.Inpainting, LocalModels.Inspect(dest).OnnxKind);
    }
}

/// <summary>ONNX models actually run through ONNX Runtime (CPU here).</summary>
public class OnnxRunTests
{
    static string Model(string name) => Path.Combine(AppContext.BaseDirectory, "Models", name);

    [Fact]
    public void Engine_Loads_WithCpu()
    {
        Assert.True(OnnxEngine.Available, OnnxEngine.LoadError);
        Assert.Contains("CPUExecutionProvider", OnnxEngine.Providers);
    }

    [Fact]
    public void InputSize_FixedAndFlexible()
    {
        Assert.Equal((320, 320), OnnxEngine.InputSize(new[] { 1, 3, 320, 320 }, 1000, 500));
        Assert.Equal((640, 320), OnnxEngine.InputSize(new[] { -1, 3, -1, -1 }, 1000, 500));
        Assert.Equal((320, 640), OnnxEngine.InputSize(new[] { 1, 3, -1, -1 }, 300, 600));
    }

    [Fact]
    public void Segment_RealPaddleDetector_FindsTheText()
    {
        // a real 2.4 MB text-detection network: its map should light up on the dark words, not on the white paper
        using var pic = new SKBitmap(640, 320);
        using (var c = new SKCanvas(pic))
        {
            c.Clear(SKColors.White);
            using var font = new SKFont(SKTypeface.Default, 64);
            using var p = new SKPaint { Color = SKColors.Black, IsAntialias = true };
            c.DrawText("LEDGE TEST", 60, 190, font, p);
        }
        var mask = OnnxEngine.Segment(Model("ch_PP-OCRv3_det_infer.onnx"), "ppocr", pic, 640, 320, ComputeDevice.Auto, out var info);
        Assert.Equal("CPU", info.Device);
        double inside = 0, outside = 0; int ni = 0, no = 0;
        for (var y = 0; y < 320; y++)
            for (var x = 0; x < 640; x++)
            {
                var textRow = y is > 140 and < 185 && x is > 80 and < 500;
                if (textRow) { inside += mask[x, y]; ni++; }
                else if (y < 100 || y > 240) { outside += mask[x, y]; no++; }
            }
        Assert.True(inside / ni > 60, $"text area {inside / ni:0}");
        Assert.True(outside / no < 15, $"paper {outside / no:0}");
        Assert.True(inside / ni > 6 * (outside / no + 1), $"text {inside / ni:0} vs paper {outside / no:0}");
    }

    [Fact]
    public void Segment_SubjectModel_MatchesTheRedCircle()
    {
        using var pic = new SKBitmap(400, 300);
        using (var c = new SKCanvas(pic))
        {
            c.Clear(new SKColor(90, 150, 220));
            using var p = new SKPaint { Color = new SKColor(210, 40, 30), IsAntialias = true };
            c.DrawCircle(200, 150, 80, p);
        }
        var mask = OnnxEngine.Segment(Model("test_u2net_redness.onnx"), "test_u2net_redness", pic, 400, 300, ComputeDevice.Cpu, out var info);
        Assert.Equal((320, 320), (info.W, info.H));
        Assert.True(mask[200, 150] > 240);
        Assert.True(mask[20, 20] < 15);
        Assert.InRange(mask.Coverage(), Math.PI * 80 * 80 / (400 * 300) - 0.03, Math.PI * 80 * 80 / (400 * 300) + 0.03);
    }

    [Fact]
    public void Inpaint_WithModel_FillsOnlyTheHole()
    {
        using var pic = new SKBitmap(300, 200);
        using (var c = new SKCanvas(pic))
        {
            c.Clear(new SKColor(40, 160, 60));
            using var p = new SKPaint { Color = SKColors.Black };
            c.DrawRect(140, 90, 20, 20, p);
        }
        var mask = new SelectionMask(300, 200);
        mask.Brush(new[] { new SKPoint(0.5f, 0.5f) }, 0.06f, 1, true);
        var model = new OnnxEngine.InpaintModel(Model("test_lama_meanfill.onnx"), ComputeDevice.Auto);
        Assert.Equal(256, model.FixedW);
        using var res = Inpaint.Fill(pic, mask, model: model)!;
        Assert.NotNull(res);
        // the patch's centre is green again (the model filled it with the mean of the known pixels)
        var centre = res.Patch.GetPixel(150 - res.Rect.Left, 100 - res.Rect.Top);
        Assert.True(centre.Green > 120 && centre.Red < 90 && centre.Blue < 110, centre.ToString());
        // far from the hole the patch is transparent: the picture there is kept as it was
        Assert.Equal(0, res.Patch.GetPixel(0, 0).Alpha);
    }
}

public class ModelConnectionTests
{
    static AiConnection Conn(ConnectionKind k, string? url = null) => new() { Id = "c1", Name = k.ToString(), Kind = k, BaseUrl = url ?? AiConnection.DefaultUrl(k) };

    [Fact]
    public void ChatUrls()
    {
        Assert.Equal("https://api.openai.com/v1/chat/completions", Conn(ConnectionKind.OpenAiCompatible).ChatUrl);
        Assert.Equal("http://localhost:11434/v1/chat/completions", Conn(ConnectionKind.Ollama).ChatUrl);
        Assert.Equal("http://localhost:1234/v1/chat/completions", Conn(ConnectionKind.LmStudio).ChatUrl);
        var old = Conn(ConnectionKind.OpenAiCompatible, "https://x.test/v1/chat/completions");
        Assert.Equal("https://x.test/v1/chat/completions", old.ChatUrl);
        Assert.Equal("https://x.test/v1", old.ApiBase);
    }

    [Fact]
    public async Task OpenAi_ListsModels_WithBearerKey_AndCategories()
    {
        var h = new FakeHandler(r => FakeHandler.Text("{\"data\":[{\"id\":\"gpt-4o-mini\",\"owned_by\":\"system\"},{\"id\":\"text-embedding-3-small\"},{\"id\":\"whisper-1\"},{\"id\":\"dall-e-3\"},{\"id\":\"sora-2\"}]}"));
        var list = await new ModelDiscovery(new HttpClient(h)).ListAsync(Conn(ConnectionKind.OpenAiCompatible), "sk-test");
        Assert.Equal("https://api.openai.com/v1/models", h.Requests[0].RequestUri!.ToString());
        Assert.Equal("Bearer sk-test", h.Requests[0].Headers.Authorization!.ToString());
        Assert.Equal(ModelCategory.Multimodal, list.Single(m => m.Name == "gpt-4o-mini").Category);
        Assert.Equal(ModelCategory.Embedding, list.Single(m => m.Name == "text-embedding-3-small").Category);
        Assert.Equal(ModelCategory.Audio, list.Single(m => m.Name == "whisper-1").Category);
        Assert.Equal(ModelCategory.ImageGeneration, list.Single(m => m.Name == "dall-e-3").Category);
        Assert.Equal(ModelCategory.Video, list.Single(m => m.Name == "sora-2").Category);
        Assert.True(list.Single(m => m.Name == "gpt-4o-mini").CanDo(AiTask.Writing));
        Assert.False(list.Single(m => m.Name == "whisper-1").CanDo(AiTask.Writing));
    }

    [Fact]
    public async Task OpenAi_WrongKey_ReadableError()
    {
        var h = new FakeHandler(r => FakeHandler.Text("{\"error\":\"bad key\"}", HttpStatusCode.Unauthorized));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new ModelDiscovery(new HttpClient(h)).ListAsync(Conn(ConnectionKind.OpenAiCompatible), "sk-x"));
        Assert.Contains("refused", ex.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ModelDiscovery(new HttpClient(h)).ListAsync(Conn(ConnectionKind.OpenAiCompatible), ""));
    }

    [Fact]
    public async Task Ollama_TagsAndCapabilities()
    {
        var h = new FakeHandler((r, body) => r.RequestUri!.AbsolutePath switch
        {
            "/api/tags" => FakeHandler.Text("{\"models\":[{\"name\":\"llama3.2:3b\",\"size\":2019393189,\"details\":{\"format\":\"gguf\",\"family\":\"llama\",\"parameter_size\":\"3.2B\",\"quantization_level\":\"Q4_K_M\"}},{\"name\":\"llava:7b\",\"size\":4700000000,\"details\":{\"family\":\"llama\"}},{\"name\":\"nomic-embed-text:latest\",\"size\":274302450,\"details\":{\"family\":\"nomic-bert\"}}]}"),
            "/api/show" when body!.Contains("llama3.2") => FakeHandler.Text("{\"capabilities\":[\"completion\",\"tools\"],\"model_info\":{\"llama.context_length\":131072}}"),
            "/api/show" when body!.Contains("llava") => FakeHandler.Text("{\"capabilities\":[\"completion\",\"vision\"]}"),
            "/api/show" => FakeHandler.Text("{\"capabilities\":[\"embedding\"]}"),
            _ => FakeHandler.Text("", HttpStatusCode.NotFound),
        });
        var list = await new ModelDiscovery(new HttpClient(h)).ListAsync(Conn(ConnectionKind.Ollama), "");
        Assert.Null(h.Requests[0].Headers.Authorization);
        var llama = list.Single(m => m.Name == "llama3.2:3b");
        Assert.Equal(ModelCategory.Text, llama.Category);
        Assert.Equal("3.2B", llama.Details["Parameters"]);
        Assert.Equal("Q4_K_M", llama.Details["Quantization"]);
        Assert.Equal("131,072 tokens", llama.Details["Context"]);
        Assert.Equal(ModelSource.Ollama, llama.Source);
        Assert.Equal(ModelCategory.Multimodal, list.Single(m => m.Name == "llava:7b").Category);
        Assert.Equal(ModelCategory.Embedding, list.Single(m => m.Name.StartsWith("nomic")).Category);
        Assert.True(llama.CanDo(AiTask.Writing));
    }

    [Fact]
    public async Task Ollama_NotRunning_SaysSo()
    {
        var h = new FakeHandler(r => throw new HttpRequestException("Connection refused"));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new ModelDiscovery(new HttpClient(h)).ListAsync(Conn(ConnectionKind.Ollama), ""));
        Assert.Contains("Is Ollama running", ex.Message);
    }

    [Fact]
    public async Task LmStudio_V0Api_AndFallback()
    {
        var h = new FakeHandler(r => r.RequestUri!.AbsolutePath == "/api/v0/models"
            ? FakeHandler.Text("{\"data\":[{\"id\":\"qwen2.5-7b-instruct\",\"type\":\"llm\",\"arch\":\"qwen2\",\"quantization\":\"Q4_K_M\",\"state\":\"not-loaded\",\"max_context_length\":32768,\"compatibility_type\":\"gguf\"},{\"id\":\"text-embedding-nomic\",\"type\":\"embeddings\"},{\"id\":\"qwen2-vl\",\"type\":\"vlm\"}]}")
            : FakeHandler.Text("", HttpStatusCode.NotFound));
        var list = await new ModelDiscovery(new HttpClient(h)).ListAsync(Conn(ConnectionKind.LmStudio), "");
        Assert.Equal(ModelCategory.Text, list.Single(m => m.Name.StartsWith("qwen2.5")).Category);
        Assert.Equal("qwen2", list.Single(m => m.Name.StartsWith("qwen2.5")).Details["Architecture"]);
        Assert.Equal(ModelCategory.Embedding, list.Single(m => m.Name.StartsWith("text-embedding")).Category);
        Assert.Equal(ModelCategory.Multimodal, list.Single(m => m.Name == "qwen2-vl").Category);

        var old = new FakeHandler(r => r.RequestUri!.AbsolutePath == "/v1/models" ? FakeHandler.Text("{\"data\":[{\"id\":\"mistral-7b\"}]}") : FakeHandler.Text("", HttpStatusCode.NotFound));
        var l2 = await new ModelDiscovery(new HttpClient(old)).ListAsync(Conn(ConnectionKind.LmStudio), "");
        Assert.Equal("mistral-7b", Assert.Single(l2).Name);
    }

    [Fact]
    public async Task Writing_ThroughOllama_SendsTheChosenModel_WithoutKey()
    {
        var h = new FakeHandler(r => FakeHandler.Text("{\"choices\":[{\"message\":{\"content\":\"OK\"}}]}"));
        var c = Conn(ConnectionKind.Ollama);
        var reply = await new AiClient(new HttpClient(h)).RunAsync(c.ChatUrl, "", "llama3.2:3b", "say ok", "hi", requireKey: false);
        Assert.Equal("OK", reply);
        Assert.Equal("http://localhost:11434/v1/chat/completions", h.Requests[0].RequestUri!.ToString());
        Assert.Null(h.Requests[0].Headers.Authorization);
        Assert.Equal("llama3.2:3b", JsonDocument.Parse(h.Bodies[0]!).RootElement.GetProperty("model").GetString());
    }
}

public class OllamaImportTests : TempDirTest
{
    [Fact]
    public async Task Import_UploadsMissingBlob_ThenCreates()
    {
        File.WriteAllBytes(P("tiny.gguf"), Encoding.ASCII.GetBytes("GGUF-test-bytes"));
        var digest = "sha256:" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(P("tiny.gguf")))).ToLowerInvariant();
        var h = new FakeHandler((r, body) =>
            r.Method == HttpMethod.Head ? FakeHandler.Text("", HttpStatusCode.NotFound)
            : r.RequestUri!.AbsolutePath.StartsWith("/api/blobs/") ? FakeHandler.Text("", HttpStatusCode.Created)
            : FakeHandler.Text("{\"status\":\"success\"}"));
        var m = new AiModel { Path = P("tiny.gguf"), Format = "gguf", Name = "Tiny Model!" };
        var name = await new OllamaImporter(new HttpClient(h)).ImportAsync("http://localhost:11434", m, OllamaImporter.SafeName(m.Name));
        Assert.Equal("tiny-model", name);
        Assert.Equal($"/api/blobs/{digest}", h.Requests[1].RequestUri!.AbsolutePath);
        Assert.Equal(HttpMethod.Post, h.Requests[1].Method);
        Assert.Equal("GGUF-test-bytes", h.Bodies[1]);
        using var create = JsonDocument.Parse(h.Bodies[2]!);
        Assert.Equal("tiny-model", create.RootElement.GetProperty("model").GetString());
        Assert.Equal(digest, create.RootElement.GetProperty("files").GetProperty("tiny.gguf").GetString());
    }

    [Fact]
    public async Task Import_ExistingBlob_NotSentAgain()
    {
        File.WriteAllBytes(P("a.gguf"), new byte[] { 1, 2, 3 });
        var h = new FakeHandler(r => FakeHandler.Text("{}"));
        await new OllamaImporter(new HttpClient(h)).ImportAsync("http://localhost:11434/", new AiModel { Path = P("a.gguf"), Format = "gguf" }, "a");
        Assert.Equal(2, h.Requests.Count);   // HEAD (already there) + create
        Assert.EndsWith("/api/create", h.Requests[1].RequestUri!.AbsolutePath);
    }

    [Fact]
    public void SafetensorsFolder_SendsWeightsConfigAndTokenizer()
    {
        var d = Directory.CreateDirectory(P("m")).FullName;
        foreach (var f in new[] { "model.safetensors", "config.json", "tokenizer.json", "tokenizer.model", "README.md", "pytorch_model.bin" }) File.WriteAllText(Path.Combine(d, f), "x");
        var files = OllamaImporter.FilesFor(new AiModel { Path = d, Format = "safetensors" }).Select(Path.GetFileName).ToList();
        Assert.Equal(new[] { "config.json", "model.safetensors", "tokenizer.json", "tokenizer.model" }, files);
    }
}

public class AiModelStoreTests : TempDirTest
{
    [Fact]
    public void Migration_MovesAiWritingIntoAConnection_Once()
    {
        var s = new LedgeSettings { AiEndpoint = "https://api.openai.com/v1/chat/completions", AiModel = "gpt-4o-mini", AiApiKeyProtected = "ENCRYPTED" };
        var store = new AiModelStore(P("models.json"));
        Assert.True(store.MigrateAiWriting(s));
        var c = Assert.Single(store.Config.Connections);
        Assert.Equal("OpenAI", c.Name);
        Assert.Equal("https://api.openai.com/v1", c.BaseUrl);
        Assert.Equal("ENCRYPTED", c.KeyProtected);
        Assert.Equal("", s.AiApiKeyProtected);               // not kept in two places
        Assert.Equal("gpt-4o-mini", store.ModelFor(AiTask.Writing)!.Name);
        Assert.False(store.MigrateAiWriting(s));
        store.Save();
        var again = new AiModelStore(P("models.json"));
        Assert.Equal("gpt-4o-mini", again.ModelFor(AiTask.Writing)!.Name);
        Assert.Equal("ENCRYPTED", again.Config.Connections[0].KeyProtected);
    }

    [Fact]
    public void Migration_NoKey_NoConnection()
    {
        var store = new AiModelStore(P("models.json"));
        Assert.True(store.MigrateAiWriting(new LedgeSettings()));
        Assert.Empty(store.Config.Connections);
    }

    [Fact]
    public void ModelFor_RespectsEnabledAndConnection()
    {
        var store = new AiModelStore(P("models.json"));
        var c = new AiConnection { Id = "o", Kind = ConnectionKind.Ollama, Name = "Ollama", BaseUrl = "http://localhost:11434" };
        store.Config.Connections.Add(c);
        var m = new AiModel { Id = AiModel.ConnId("o", "llama"), Name = "llama", Category = ModelCategory.Text, Source = ModelSource.Ollama, ConnectionId = "o" };
        store.MergeConnectionModels(c, new[] { m });
        store.SetDefault(AiTask.Writing, m.Id);
        Assert.Same(m, store.ModelFor(AiTask.Writing));
        m.Enabled = false;
        Assert.Null(store.ModelFor(AiTask.Writing));
        m.Enabled = true; c.Enabled = false;
        Assert.Null(store.ModelFor(AiTask.Writing));
        Assert.Empty(store.Candidates(AiTask.Writing));
    }

    [Fact]
    public void Refresh_KeepsEnabledChoice_RemovesGoneModels()
    {
        var store = new AiModelStore(P("models.json"));
        var c = new AiConnection { Id = "o", Kind = ConnectionKind.Ollama };
        store.Config.Connections.Add(c);
        store.MergeConnectionModels(c, new[] { ModelCatalog.FromApiId(c, "a"), ModelCatalog.FromApiId(c, "b") });
        store.Config.Models[0].Enabled = false;
        store.MergeConnectionModels(c, new[] { ModelCatalog.FromApiId(c, "a"), ModelCatalog.FromApiId(c, "c") });
        Assert.False(store.Model(AiModel.ConnId("o", "a"))!.Enabled);
        Assert.Null(store.Model(AiModel.ConnId("o", "b")));
        Assert.NotNull(store.Model(AiModel.ConnId("o", "c")));
    }

    [Fact]
    public void BuiltIn_ForImageTasks()
    {
        var store = new AiModelStore(P("models.json"));
        store.SetDefault(AiTask.SubjectDetection, AiTasks.BuiltIn);
        Assert.Null(store.ModelFor(AiTask.SubjectDetection));
        Assert.True(AiTasks.HasBuiltIn(AiTask.ObjectRemoval));
        Assert.False(AiTasks.HasBuiltIn(AiTask.Writing));
    }

    [Fact]
    public void RemovedConnection_TakesItsModels()
    {
        File.WriteAllText(P("models.json"), "{\"connections\":[],\"models\":[{\"id\":\"conn:x:a\",\"name\":\"a\",\"connectionId\":\"x\"},{\"id\":\"file:/m.onnx\",\"name\":\"m\",\"source\":\"LocalFile\"}]}");
        var store = new AiModelStore(P("models.json"));
        Assert.Equal("m", Assert.Single(store.Config.Models).Name);
    }
}
