using System.Text;
using System.Text.Json;

namespace Ledge.Core;

/// <summary>Reads model files' headers (never runs them): GGUF, Safetensors and ONNX.</summary>
public static class LocalModels
{
    public static readonly string[] Extensions = { ".gguf", ".onnx", ".safetensors" };

    /// <summary>Formats that can run code when loaded (Python pickle). Ledge never opens them.</summary>
    public static readonly string[] Unsafe = { ".pt", ".pth", ".ckpt", ".pkl", ".bin" };

    public static bool IsModelFile(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public sealed record ScanResult(List<AiModel> Models, List<string> Failed, int SkippedUnsafe, int SkippedParts);

    /// <summary>Finds model files under a folder (up to 6 levels deep). A Safetensors model split into parts is one entry.</summary>
    public static ScanResult Scan(string folder, CancellationToken ct = default)
    {
        var models = new List<AiModel>(); var failed = new List<string>();
        int unsafeCount = 0, parts = 0;
        var seenSafetensorDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Walk(folder, 6))
        {
            ct.ThrowIfCancellationRequested();
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (Unsafe.Contains(ext)) { if (new FileInfo(f).Length > 1_000_000) unsafeCount++; continue; }
            if (!Extensions.Contains(ext)) continue;
            if (f.EndsWith(".onnx_data", StringComparison.OrdinalIgnoreCase)) continue;
            if (ext == ".safetensors")
            {
                var dir = Path.GetDirectoryName(f)!;
                if (!seenSafetensorDirs.Add(dir)) { parts++; continue; }
            }
            try { models.Add(Inspect(f)); }
            catch (Exception ex) { failed.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
        }
        return new ScanResult(models, failed, unsafeCount, parts);
    }

    static IEnumerable<string> Walk(string dir, int depth)
    {
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(dir).ToList(); } catch { yield break; }
        foreach (var f in files) yield return f;
        if (depth <= 0) yield break;
        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(dir).ToList(); } catch { yield break; }
        foreach (var d in dirs)
        {
            var n = Path.GetFileName(d);
            if (n.StartsWith('.') || n is "node_modules" or "__pycache__") continue;
            foreach (var f in Walk(d, depth - 1)) yield return f;
        }
    }

    public static AiModel Inspect(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (Unsafe.Contains(ext)) throw new InvalidOperationException("This is a Python pickle file, which can run code when it is loaded. Ledge doesn't open these; use a .safetensors, .gguf or .onnx version of the model.");
        return ext switch
        {
            ".gguf" => Gguf(path),
            ".safetensors" => Safetensors(path),
            ".onnx" => Onnx(path),
            _ => throw new InvalidOperationException("Not a supported model file (GGUF, ONNX or Safetensors)."),
        };
    }

    static AiModel Base(string path, string format) => new()
    {
        Id = AiModel.FileId(path), Path = Path.GetFullPath(path), Source = ModelSource.LocalFile, Format = format,
        SizeBytes = new FileInfo(path).Length, Name = Path.GetFileNameWithoutExtension(path),
    };

    // ------------------------------------------------------------------ GGUF

    public static AiModel Gguf(string path)
    {
        var m = Base(path, "gguf");
        var kv = ReadGgufMetadata(path, out var version, out var tensors);
        m.Details["GGUF version"] = version.ToString();
        m.Details["Tensors"] = tensors.ToString("N0");
        string S(string k) => kv.TryGetValue(k, out var v) ? v : "";
        var arch = S("general.architecture");
        if (S("general.name") is { Length: > 0 } nm) m.Name = nm;
        if (arch.Length > 0) m.Details["Architecture"] = arch;
        if (S("general.size_label") is { Length: > 0 } sl) m.Details["Parameters"] = sl;
        if (S("general.file_type") is { Length: > 0 } ft && int.TryParse(ft, out var fti)) m.Details["Quantization"] = GgufFileType(fti);
        if (S(arch + ".context_length") is { Length: > 0 } ctx && long.TryParse(ctx, out var ctxl)) m.Details["Context"] = ctxl.ToString("N0") + " tokens";
        if (S("general.license") is { Length: > 0 } lic) m.Details["Licence"] = lic;
        var a = arch.ToLowerInvariant();
        m.Category = a switch
        {
            "clip" => ModelCategory.Other,
            "bert" or "nomic-bert" or "jina-bert-v2" or "t5encoder" or "modern-bert" => ModelCategory.Embedding,
            _ when kv.Keys.Any(k => k.StartsWith("clip.vision")) => ModelCategory.Other,
            _ => ModelCategory.Text,
        };
        m.Capabilities = m.Category switch { ModelCategory.Embedding => new() { "embeddings" }, ModelCategory.Text => new() { "chat" }, _ => new() };
        m.Compatible = false;
        m.Note = a == "clip"
            ? "A vision projector (mmproj) that goes with a chat model in LM Studio or llama.cpp. It isn't a model on its own."
            : "GGUF runs in Ollama or LM Studio, not inside Ledge. Use \"Add to Ollama\", then pick it from the Ollama connection.";
        return m;
    }

    static string GgufFileType(int t) => t switch
    {
        0 => "F32", 1 => "F16", 2 => "Q4_0", 3 => "Q4_1", 7 => "Q8_0", 8 => "Q5_0", 9 => "Q5_1", 10 => "Q2_K", 11 => "Q3_K_S", 12 => "Q3_K_M", 13 => "Q3_K_L",
        14 => "Q4_K_S", 15 => "Q4_K_M", 16 => "Q5_K_S", 17 => "Q5_K_M", 18 => "Q6_K", 19 => "IQ2_XXS", 20 => "IQ2_XS", 24 => "IQ1_S", 25 => "IQ4_NL", 26 => "IQ3_S",
        28 => "IQ4_XS", 30 => "BF16", 32 => "TQ1_0", 33 => "TQ2_0", 38 => "MXFP4",
        _ => "type " + t,
    };

    /// <summary>Reads the key/value metadata at the start of a GGUF file. Arrays are skipped (only their size is noted).</summary>
    public static Dictionary<string, string> ReadGgufMetadata(string path, out uint version, out ulong tensorCount)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        using var r = new BinaryReader(fs, Encoding.UTF8);
        if (r.ReadUInt32() != 0x46554747) throw new InvalidDataException("Not a GGUF file (wrong signature).");
        version = r.ReadUInt32();
        if (version is < 2 or > 3) throw new InvalidDataException($"GGUF version {version} isn't supported.");
        tensorCount = r.ReadUInt64();
        var kvCount = r.ReadUInt64();
        if (kvCount > 100_000) throw new InvalidDataException("GGUF header looks damaged.");
        var kv = new Dictionary<string, string>();
        for (ulong i = 0; i < kvCount; i++)
        {
            var key = Str(r);
            var type = r.ReadUInt32();
            var v = Value(r, type);
            if (v != null) kv[key] = v;
        }
        return kv;

        static string Str(BinaryReader r)
        {
            var n = r.ReadUInt64();
            if (n > 1 << 24) throw new InvalidDataException("GGUF string too long.");
            return Encoding.UTF8.GetString(r.ReadBytes((int)n));
        }
        static string? Value(BinaryReader r, uint t)
        {
            switch (t)
            {
                case 0: return r.ReadByte().ToString();
                case 1: return r.ReadSByte().ToString();
                case 2: return r.ReadUInt16().ToString();
                case 3: return r.ReadInt16().ToString();
                case 4: return r.ReadUInt32().ToString();
                case 5: return r.ReadInt32().ToString();
                case 6: return r.ReadSingle().ToString(System.Globalization.CultureInfo.InvariantCulture);
                case 7: return r.ReadByte() != 0 ? "true" : "false";
                case 8: return Str(r);
                case 10: return r.ReadUInt64().ToString();
                case 11: return r.ReadInt64().ToString();
                case 12: return r.ReadDouble().ToString(System.Globalization.CultureInfo.InvariantCulture);
                case 9:
                    var et = r.ReadUInt32(); var count = r.ReadUInt64();
                    var fixedSize = et switch { 0 or 1 or 7 => 1, 2 or 3 => 2, 4 or 5 or 6 => 4, 10 or 11 or 12 => 8, _ => 0 };
                    if (fixedSize > 0) r.BaseStream.Seek((long)count * fixedSize, SeekOrigin.Current);
                    else for (ulong j = 0; j < count; j++) Value(r, et);
                    return null;
                default: throw new InvalidDataException($"Unknown GGUF value type {t}.");
            }
        }
    }

    // ------------------------------------------------------------------ Safetensors

    public static AiModel Safetensors(string path)
    {
        var m = Base(path, "safetensors");
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var shards = Directory.EnumerateFiles(dir, "*.safetensors").ToList();
        long totalSize = 0, parameters = 0; int tensors = 0; var dtypes = new SortedSet<string>();
        foreach (var f in shards)
        {
            var (meta, header) = ReadSafetensorsHeader(f);
            totalSize += new FileInfo(f).Length;
            foreach (var p in header)
            {
                tensors++;
                if (p.Value.TryGetProperty("dtype", out var dt)) dtypes.Add(dt.GetString() ?? "");
                if (p.Value.TryGetProperty("shape", out var sh)) { long n = 1; foreach (var d in sh.EnumerateArray()) n *= d.GetInt64(); parameters += n; }
            }
            if (f == Path.GetFullPath(path)) foreach (var (k, v) in meta) if (k is "format" or "modelspec.architecture" or "modelspec.title") m.Details[k] = v;
        }
        m.SizeBytes = totalSize;
        if (shards.Count > 1) { m.Details["Files"] = $"{shards.Count} parts"; m.Path = dir; m.Id = AiModel.FileId(dir); }
        m.Details["Tensors"] = tensors.ToString("N0");
        m.Details["Parameters"] = parameters >= 1_000_000_000 ? $"{parameters / 1e9:0.#}B" : $"{parameters / 1e6:0.#}M";
        if (dtypes.Count > 0) m.Details["Precision"] = string.Join(", ", dtypes);

        // the folder's config tells what kind of model it is
        string arch = "", modelType = "";
        var cfg = Path.Combine(dir, "config.json");
        if (File.Exists(cfg))
        {
            try
            {
                using var d = JsonDocument.Parse(File.ReadAllText(cfg));
                if (d.RootElement.TryGetProperty("architectures", out var a) && a.ValueKind == JsonValueKind.Array && a.GetArrayLength() > 0) arch = a[0].GetString() ?? "";
                if (d.RootElement.TryGetProperty("model_type", out var mt)) modelType = mt.GetString() ?? "";
                if (d.RootElement.TryGetProperty("_name_or_path", out var np) && np.GetString() is { Length: > 0 } nps) m.Name = nps.Split('/').Last();
                else if (shards.Count > 1 || Path.GetFileNameWithoutExtension(path).StartsWith("model")) m.Name = Path.GetFileName(dir);
            }
            catch (JsonException) { }
        }
        if (File.Exists(Path.Combine(Path.GetDirectoryName(dir) ?? dir, "model_index.json")) || File.Exists(Path.Combine(dir, "model_index.json"))) arch = "diffusers";
        if (arch.Length > 0) m.Details["Architecture"] = arch;
        if (modelType.Length > 0) m.Details["Model type"] = modelType;
        var al = (arch + " " + modelType).ToLowerInvariant();
        m.Category = al switch
        {
            _ when al.Contains("diffusers") || al.Contains("unet") || al.Contains("diffusion") => ModelCategory.ImageGeneration,
            _ when al.Contains("whisper") || al.Contains("wav2vec") || al.Contains("speech") || al.Contains("audio") => ModelCategory.Audio,
            _ when al.Contains("clip") || al.Contains("vision") || al.Contains("llava") || al.Contains("vl") => ModelCategory.Multimodal,
            _ when al.Contains("forcausallm") || al.Contains("forconditionalgeneration") => ModelCategory.Text,
            _ when al.Contains("bert") || al.Contains("sentence") => ModelCategory.Embedding,
            _ => ModelCategory.Other,
        };
        m.Compatible = false;
        m.Note = m.Category == ModelCategory.Text && OllamaSafetensorsArchs.Any(x => al.Contains(x))
            ? "Safetensors weights don't run inside Ledge. Ollama can import this architecture: use \"Add to Ollama\"."
            : "Safetensors weights don't run inside Ledge, and Ollama may not support this architecture. Use an ONNX or GGUF version.";
        return m;
    }

    static readonly string[] OllamaSafetensorsArchs = { "llama", "mistral", "gemma", "phi3", "qwen2", "mllama" };

    public static (Dictionary<string, string> Meta, Dictionary<string, JsonElement> Tensors) ReadSafetensorsHeader(string path)
    {
        using var fs = File.OpenRead(path);
        var lenBytes = new byte[8];
        if (fs.Read(lenBytes, 0, 8) != 8) throw new InvalidDataException("File too short.");
        var len = BitConverter.ToUInt64(lenBytes);
        if (len == 0 || len > 100_000_000 || (long)len > fs.Length - 8) throw new InvalidDataException("Not a Safetensors file (bad header size).");
        var buf = new byte[len];
        fs.ReadExactly(buf);
        using var doc = JsonDocument.Parse(buf);
        var meta = new Dictionary<string, string>(); var tensors = new Dictionary<string, JsonElement>();
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            if (p.Name == "__metadata__") { foreach (var q in p.Value.EnumerateObject()) meta[q.Name] = q.Value.ToString(); }
            else tensors[p.Name] = p.Value.Clone();
        }
        return (meta, tensors);
    }

    // ------------------------------------------------------------------ ONNX

    public sealed record OnnxTensor(string Name, int ElemType, long[] Dims, string[] DimNames)
    {
        public string Describe() => $"{Name} {OnnxInfo.TypeName(ElemType)}[{string.Join("×", Dims.Select((d, i) => d > 0 ? d.ToString() : DimNames[i].Length > 0 ? DimNames[i] : "?"))}]";
    }

    public sealed class OnnxInfo
    {
        public long IrVersion; public string Producer = ""; public string ProducerVersion = ""; public List<(string Domain, long Version)> Opsets = new();
        public List<OnnxTensor> Inputs = new(); public List<OnnxTensor> Outputs = new(); public HashSet<string> Initializers = new();
        public Dictionary<string, string> Metadata = new(); public bool ExternalData;
        public IEnumerable<OnnxTensor> RealInputs => Inputs.Where(i => !Initializers.Contains(i.Name));

        public static string TypeName(int t) => t switch { 1 => "float", 2 => "uint8", 3 => "int8", 6 => "int32", 7 => "int64", 9 => "bool", 10 => "float16", 11 => "double", 16 => "bfloat16", _ => "type" + t };
    }

    public static AiModel Onnx(string path)
    {
        var m = Base(path, "onnx");
        var info = ReadOnnx(path);
        if (info.Producer.Length > 0) m.Details["Made with"] = (info.Producer + " " + info.ProducerVersion).Trim();
        m.Details["Opset"] = string.Join(", ", info.Opsets.Where(o => o.Domain is "" or "ai.onnx").Select(o => o.Version.ToString()).DefaultIfEmpty("?"));
        m.Details["Inputs"] = string.Join("; ", info.RealInputs.Select(i => i.Describe()));
        m.Details["Outputs"] = string.Join("; ", info.Outputs.Select(i => i.Describe()));
        foreach (var (k, v) in info.Metadata.Take(6)) m.Details["Metadata " + k] = v.Length > 80 ? v[..80] + "…" : v;
        var dataFile = path + "_data";
        if (info.ExternalData) { m.Details["Weights"] = "In a separate file next to it"; if (File.Exists(dataFile)) m.SizeBytes += new FileInfo(dataFile).Length; }
        m.OnnxKind = Classify(info);
        var ins = info.RealInputs.ToList();
        m.Category = m.OnnxKind switch
        {
            OnnxKind.Segmentation or OnnxKind.Inpainting => ModelCategory.ImageEditing,
            _ when ins.Any(i => i.Name.Contains("input_ids") || i.Name.Contains("attention_mask")) =>
                info.Outputs.Any(o => o.Name.Contains("embed") || o.Name.Contains("pooler") || o.Name == "last_hidden_state") ? ModelCategory.Embedding : ModelCategory.Text,
            _ when ins.Any(i => i.Name is "sr" or "audio" or "input_features" or "waveform" || i.Name.Contains("pcm") || i.Name.Contains("audio")) => ModelCategory.Audio,
            _ when ins.Any(i => i.Name.Contains("pixel_values")) && ins.Any(i => i.Name.Contains("input_ids")) => ModelCategory.Multimodal,
            _ when ins.Any(i => i.Name is "sample" or "timestep" || i.Name.Contains("latent")) => ModelCategory.ImageGeneration,
            _ => ModelCategory.Other,
        };
        m.Compatible = true;
        m.Capabilities = m.OnnxKind switch
        {
            OnnxKind.Segmentation => new() { "picture → mask" },
            OnnxKind.Inpainting => new() { "picture + mask → picture" },
            _ => new(),
        };
        m.Note = m.OnnxKind switch
        {
            OnnxKind.Segmentation => "Picture in, mask out: can be used to detect the subject in the image editor's Background tab. Runs inside Ledge with ONNX Runtime.",
            OnnxKind.Inpainting => "Picture and mask in, picture out: can be used by the Magic Eraser. Runs inside Ledge with ONNX Runtime.",
            _ => "Runs with ONNX Runtime, but no Ledge feature uses this kind of model yet.",
        };
        return m;
    }

    /// <summary>Decides from the inputs and outputs whether Ledge can use the model, and for what.</summary>
    public static OnnxKind Classify(OnnxInfo info)
    {
        var ins = info.RealInputs.ToList();
        static bool Img(OnnxTensor t, int ch) => t.Dims.Length == 4 && (t.Dims[1] == ch) && t.ElemType is 1 or 2 or 10;
        if (ins.Count == 2 && info.Outputs.Count >= 1)
        {
            var img = ins.FirstOrDefault(t => Img(t, 3)); var mask = ins.FirstOrDefault(t => Img(t, 1));
            if (img != null && mask != null && Img(info.Outputs[0], 3)) return OnnxKind.Inpainting;
        }
        if (ins.Count == 1 && Img(ins[0], 3) && info.Outputs.Count >= 1 && Img(info.Outputs[0], 1)) return OnnxKind.Segmentation;
        return OnnxKind.Unknown;
    }

    /// <summary>A small protobuf reader for the parts of ModelProto Ledge shows; tensor data is skipped, not loaded.</summary>
    public static OnnxInfo ReadOnnx(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var info = new OnnxInfo();
        var pb = new Pb(fs);
        var sawGraph = false;
        while (pb.Pos < fs.Length)
        {
            var (field, wire) = pb.Tag();
            switch (field, wire)
            {
                case (1, 0): info.IrVersion = (long)pb.Varint(); break;
                case (2, 2): info.Producer = pb.String(); break;
                case (3, 2): info.ProducerVersion = pb.String(); break;
                case (7, 2): sawGraph = true; Graph(pb, pb.End(), info); break;
                case (8, 2): info.Opsets.Add(Opset(pb, pb.End())); break;
                case (14, 2): { var end = pb.End(); string k = "", v = ""; while (pb.Pos < end) { var (f2, w2) = pb.Tag(); if (f2 == 1 && w2 == 2) k = pb.String(); else if (f2 == 2 && w2 == 2) v = pb.String(); else pb.Skip(w2); } info.Metadata[k] = v; break; }
                default: pb.Skip(wire); break;
            }
        }
        if (!sawGraph || info.IrVersion == 0) throw new InvalidDataException("Not an ONNX model (no graph found).");
        return info;
    }

    static (string, long) Opset(Pb pb, long end)
    {
        string d = ""; long v = 0;
        while (pb.Pos < end) { var (f, w) = pb.Tag(); if (f == 1 && w == 2) d = pb.String(); else if (f == 2 && w == 0) v = (long)pb.Varint(); else pb.Skip(w); }
        return (d, v);
    }

    static void Graph(Pb pb, long end, OnnxInfo info)
    {
        while (pb.Pos < end)
        {
            var (f, w) = pb.Tag();
            if (w == 2 && f is 11 or 12) { var t = ValueInfo(pb, pb.End()); (f == 11 ? info.Inputs : info.Outputs).Add(t); }
            else if (w == 2 && f == 5) { var e = pb.End(); var (name, ext) = InitializerName(pb, e); info.Initializers.Add(name); info.ExternalData |= ext; pb.Seek(e); }
            else pb.Skip(w);
        }
        pb.Seek(end);
    }

    static (string, bool) InitializerName(Pb pb, long end)
    {
        string name = ""; bool ext = false;
        while (pb.Pos < end) { var (f, w) = pb.Tag(); if (f == 8 && w == 2) name = pb.String(); else if (f == 14 && w == 0) ext = pb.Varint() == 1; else pb.Skip(w); }
        return (name, ext);
    }

    static OnnxTensor ValueInfo(Pb pb, long end)
    {
        string name = ""; int elem = 0; var dims = new List<long>(); var names = new List<string>();
        while (pb.Pos < end)
        {
            var (f, w) = pb.Tag();
            if (f == 1 && w == 2) name = pb.String();
            else if (f == 2 && w == 2)
            {
                var tEnd = pb.End();
                while (pb.Pos < tEnd)
                {
                    var (tf, tw) = pb.Tag();
                    if (tf == 1 && tw == 2)
                    {
                        var ttEnd = pb.End();
                        while (pb.Pos < ttEnd)
                        {
                            var (xf, xw) = pb.Tag();
                            if (xf == 1 && xw == 0) elem = (int)pb.Varint();
                            else if (xf == 2 && xw == 2)
                            {
                                var sEnd = pb.End();
                                while (pb.Pos < sEnd)
                                {
                                    var (sf, sw) = pb.Tag();
                                    if (sf == 1 && sw == 2)
                                    {
                                        var dEnd = pb.End(); long dv = 0; string dp = "";
                                        while (pb.Pos < dEnd) { var (df, dw) = pb.Tag(); if (df == 1 && dw == 0) dv = (long)pb.Varint(); else if (df == 2 && dw == 2) dp = pb.String(); else pb.Skip(dw); }
                                        dims.Add(dv); names.Add(dp);
                                    }
                                    else pb.Skip(sw);
                                }
                            }
                            else pb.Skip(xw);
                        }
                    }
                    else pb.Skip(tw);
                }
            }
            else pb.Skip(w);
        }
        return new OnnxTensor(name, elem, dims.ToArray(), names.ToArray());
    }

    sealed class Pb
    {
        readonly Stream _s;
        public Pb(Stream s) => _s = s;
        public long Pos => _s.Position;
        public void Seek(long p) => _s.Position = p;
        public ulong Varint()
        {
            ulong v = 0; var shift = 0;
            while (true)
            {
                var b = _s.ReadByte();
                if (b < 0) throw new InvalidDataException("Unexpected end of the ONNX file.");
                v |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return v;
                shift += 7;
                if (shift > 63) throw new InvalidDataException("Damaged ONNX file.");
            }
        }
        /// <summary>Reads a length and returns where that field ends.</summary>
        public long End() { var n = (long)Varint(); return _s.Position + n; }
        public (int Field, int Wire) Tag() { var t = Varint(); return ((int)(t >> 3), (int)(t & 7)); }
        public string String()
        {
            var n = (long)Varint();
            if (n < 0 || n > 1 << 24) throw new InvalidDataException("Damaged ONNX file.");
            var b = new byte[n]; _s.ReadExactly(b); return Encoding.UTF8.GetString(b);
        }
        public void Skip(int wire)
        {
            switch (wire)
            {
                case 0: Varint(); break;
                case 1: _s.Position += 8; break;
                case 2: var n = (long)Varint(); if (n < 0 || _s.Position + n > _s.Length) throw new InvalidDataException("Damaged ONNX file."); _s.Position += n; break;
                case 5: _s.Position += 4; break;
                default: throw new InvalidDataException("Not an ONNX file.");
            }
        }
    }

    /// <summary>Copies a model into the models folder (with its external weights or its Safetensors folder). Returns the new path.</summary>
    public static string CopyInto(string folder, string path)
    {
        Directory.CreateDirectory(folder);
        if (Directory.Exists(path))
        {
            var dest = Path.Combine(folder, Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, '/')));
            Directory.CreateDirectory(dest);
            foreach (var f in Directory.EnumerateFiles(path)) File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), true);
            return dest;
        }
        var target = Path.Combine(folder, Path.GetFileName(path));
        if (Path.GetFullPath(target) != Path.GetFullPath(path))
        {
            File.Copy(path, target, true);
            if (File.Exists(path + "_data")) File.Copy(path + "_data", target + "_data", true);
        }
        return target;
    }
}
