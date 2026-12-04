using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace Ledge.Core;

/// <summary>Runs ONNX models inside Ledge with ONNX Runtime: on the GPU through DirectML where the Windows build has it, else on the CPU.
/// An ONNX file is a graph of maths operations: loading it can't run code, unlike Python pickle files.</summary>
public static class OnnxEngine
{
    static string[]? s_providers;
    static string? s_error;

    /// <summary>Execution providers the bundled ONNX Runtime offers (e.g. CPUExecutionProvider, DmlExecutionProvider).</summary>
    public static string[] Providers
    {
        get
        {
            if (s_providers != null) return s_providers;
            try { s_providers = OrtEnv.Instance().GetAvailableProviders(); }
            catch (Exception ex) { s_error = ex.Message; s_providers = Array.Empty<string>(); }
            return s_providers;
        }
    }

    public static bool Available => Providers.Length > 0;
    public static string? LoadError { get { _ = Providers; return s_error; } }
    public static bool HasDirectML => Providers.Contains("DmlExecutionProvider");
    public static string Version { get { try { return OrtEnv.Instance().GetVersionString(); } catch { return "?"; } } }

    sealed record Cached(InferenceSession Session, string Device, DateTime Stamp);
    static readonly Dictionary<string, Cached> s_sessions = new();

    /// <summary>Opens (or reuses) a session. <paramref name="device"/> says where it really runs: "GPU (DirectML)" or "CPU".</summary>
    public static InferenceSession Open(string path, ComputeDevice want, out string device)
    {
        if (!Available) throw new InvalidOperationException("ONNX Runtime couldn't be loaded: " + (LoadError ?? "unknown error"));
        if (!File.Exists(path)) throw new FileNotFoundException("The model file is missing: " + path);
        var key = path + "|" + want;
        var stamp = File.GetLastWriteTimeUtc(path);
        lock (s_sessions)
        {
            if (s_sessions.TryGetValue(key, out var c) && c.Stamp == stamp) { device = c.Device; return c.Session; }
            if (c != null) { c.Session.Dispose(); s_sessions.Remove(key); }
        }
        InferenceSession? s = null; device = "CPU";
        if (want != ComputeDevice.Cpu && HasDirectML)
        {
            try
            {
                var o = new SessionOptions();
                // DirectML needs these two settings
                o.EnableMemoryPattern = false; o.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
                o.AppendExecutionProvider_DML(0);
                s = new InferenceSession(path, o);
                device = "GPU (DirectML)";
            }
            catch (Exception) when (want == ComputeDevice.Auto) { s = null; }
        }
        if (s == null)
        {
            if (want == ComputeDevice.Gpu && !HasDirectML) throw new InvalidOperationException("GPU was chosen, but this build of ONNX Runtime has no GPU support here. Choose Automatic or CPU.");
            var o = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
            o.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount - 1);
            s = new InferenceSession(path, o);
            device = "CPU";
        }
        lock (s_sessions) s_sessions[key] = new Cached(s, device, stamp);
        return s;
    }

    public static void ForgetAll()
    {
        lock (s_sessions) { foreach (var c in s_sessions.Values) c.Session.Dispose(); s_sessions.Clear(); }
    }

    static (float[] Mean, float[] Std) Norm(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("isnet") || n.Contains("rmbg") || n.Contains("bria")) return (new[] { 0.5f, 0.5f, 0.5f }, new[] { 1f, 1f, 1f });
        if (n.Contains("modnet") || n.Contains("migan")) return (new[] { 0.5f, 0.5f, 0.5f }, new[] { 0.5f, 0.5f, 0.5f });
        return (new[] { 0.485f, 0.456f, 0.406f }, new[] { 0.229f, 0.224f, 0.225f }); // ImageNet (U²-Net, BiRefNet, PaddleOCR…)
    }

    /// <summary>Size to feed a model: its fixed size, or (for flexible inputs) the picture scaled so the long side is
    /// <paramref name="longSide"/>, rounded to a multiple of 32.</summary>
    public static (int W, int H) InputSize(int[] dims, int picW, int picH, int longSide = 640, int multiple = 32)
    {
        int fh = dims.Length == 4 ? dims[2] : -1, fw = dims.Length == 4 ? dims[3] : -1;
        if (fh > 0 && fw > 0) return (fw, fh);
        var s = longSide / (double)Math.Max(picW, picH);
        int R(double v) => Math.Max(multiple, (int)Math.Round(v / multiple) * multiple);
        int w = fw > 0 ? fw : R(picW * s), h = fh > 0 ? fh : R(picH * s);
        return (w, h);
    }

    public sealed record RunInfo(string Device, TimeSpan Time, int W, int H);

    /// <summary>Subject detection: the model's first output is a 1-channel map, scaled to 0…255 and to the asked size.</summary>
    public static SelectionMask Segment(string path, string name, SKBitmap picture, int outW, int outH, ComputeDevice dev, out RunInfo info)
    {
        var sw = Stopwatch.StartNew();
        var s = Open(path, dev, out var device);
        var input = s.InputMetadata.First();
        var dims = input.Value.Dimensions;
        var (w, h) = InputSize(dims, picture.Width, picture.Height);
        using var small = PixelBuf.Scale(picture, w, h);
        var rgba = PixelBuf.Rgba(small);
        NamedOnnxValue value;
        if (input.Value.ElementType == typeof(byte))
        {
            var t = new DenseTensor<byte>(new[] { 1, 3, h, w });
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) for (var c = 0; c < 3; c++) t[0, c, y, x] = rgba[(y * w + x) * 4 + c];
            value = NamedOnnxValue.CreateFromTensor(input.Key, t);
        }
        else
        {
            var (mean, std) = Norm(name);
            var t = new DenseTensor<float>(new[] { 1, 3, h, w });
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) for (var c = 0; c < 3; c++) t[0, c, y, x] = (rgba[(y * w + x) * 4 + c] / 255f - mean[c]) / std[c];
            value = NamedOnnxValue.CreateFromTensor(input.Key, t);
        }
        using var results = s.Run(new[] { value });
        var outT = results.First();
        float[] map;
        int oh, ow;
        if (outT.Value is Tensor<float> ft) { oh = ft.Dimensions[^2]; ow = ft.Dimensions[^1]; map = ft.ToArray(); }
        else if (outT.Value is Tensor<byte> bt) { oh = bt.Dimensions[^2]; ow = bt.Dimensions[^1]; map = bt.ToArray().Select(v => (float)v).ToArray(); }
        else throw new InvalidOperationException("The model's output isn't a picture-sized map.");
        if (map.Length < ow * oh) throw new InvalidOperationException("The model's output has an unexpected shape.");
        float mn = float.MaxValue, mx = float.MinValue;
        for (var i = 0; i < ow * oh; i++) { mn = Math.Min(mn, map[i]); mx = Math.Max(mx, map[i]); }
        var a = new byte[ow * oh];
        if (mx - mn > 1e-4f) for (var i = 0; i < a.Length; i++) a[i] = (byte)Math.Clamp((map[i] - mn) / (mx - mn) * 255f + 0.5f, 0, 255);
        var mask = new SelectionMask(ow, oh, a);
        info = new RunInfo(device, sw.Elapsed, w, h);
        return mask.Width == outW && mask.Height == outH ? mask : mask.Resized(outW, outH);
    }

    /// <summary>An inpainting model as a solver for <see cref="Inpaint.Fill"/>: picture (RGB 0…255) and hole in, picture out.
    /// Works with LaMa-style models (float picture 0…1, mask 1 = hole) and MI-GAN-style ones (uint8, mask 255 = keep).</summary>
    public sealed class InpaintModel
    {
        readonly InferenceSession _s;
        readonly string _img, _mask;
        readonly bool _u8;
        public string Device { get; }
        public int? FixedW { get; } public int? FixedH { get; }

        public InpaintModel(string path, ComputeDevice dev)
        {
            _s = Open(path, dev, out var d); Device = d;
            var ins = _s.InputMetadata.ToList();
            _img = ins.First(i => i.Value.Dimensions.Length == 4 && i.Value.Dimensions[1] == 3).Key;
            _mask = ins.First(i => i.Value.Dimensions.Length == 4 && i.Value.Dimensions[1] == 1).Key;
            var dims = _s.InputMetadata[_img].Dimensions;
            _u8 = _s.InputMetadata[_img].ElementType == typeof(byte);
            if (dims[2] > 0 && dims[3] > 0) { FixedH = dims[2]; FixedW = dims[3]; }
        }

        /// <summary>Work size for a region: the model's own size, or the region scaled to at most 512 across in steps of 8.</summary>
        public (int W, int H) WorkSize(int rw, int rh)
        {
            if (FixedW is { } fw && FixedH is { } fh) return (fw, fh);
            var s = Math.Min(1.0, 512.0 / Math.Max(rw, rh));
            int R(double v) => Math.Max(64, (int)Math.Round(v / 8) * 8);
            return (R(rw * s), R(rh * s));
        }

        public float[] Run(float[] img, bool[] hole, int w, int h, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            NamedOnnxValue iv, mv;
            if (_u8)
            {
                var it = new DenseTensor<byte>(new[] { 1, 3, h, w }); var mt = new DenseTensor<byte>(new[] { 1, 1, h, w });
                for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
                {
                    var p = y * w + x;
                    for (var c = 0; c < 3; c++) it[0, c, y, x] = (byte)Math.Clamp(img[p * 3 + c], 0, 255);
                    mt[0, 0, y, x] = hole[p] ? (byte)0 : (byte)255;
                }
                iv = NamedOnnxValue.CreateFromTensor(_img, it); mv = NamedOnnxValue.CreateFromTensor(_mask, mt);
            }
            else
            {
                var it = new DenseTensor<float>(new[] { 1, 3, h, w }); var mt = new DenseTensor<float>(new[] { 1, 1, h, w });
                for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
                {
                    var p = y * w + x;
                    for (var c = 0; c < 3; c++) it[0, c, y, x] = hole[p] ? 0 : img[p * 3 + c] / 255f;
                    mt[0, 0, y, x] = hole[p] ? 1 : 0;
                }
                iv = NamedOnnxValue.CreateFromTensor(_img, it); mv = NamedOnnxValue.CreateFromTensor(_mask, mt);
            }
            using var res = _s.Run(new[] { iv, mv });
            var o = res.First();
            var result = new float[w * h * 3];
            if (o.Value is Tensor<float> ft)
            {
                if (ft.Dimensions[^2] != h || ft.Dimensions[^1] != w) throw new InvalidOperationException("The model returned a picture of a different size.");
                var max = 0f; foreach (var v in ft) max = Math.Max(max, v);
                var k = max <= 1.5f ? 255f : 1f;   // LaMa exports differ: some give 0…1, some 0…255
                for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) for (var c = 0; c < 3; c++) result[(y * w + x) * 3 + c] = Math.Clamp(ft[0, c, y, x] * k, 0, 255);
            }
            else if (o.Value is Tensor<byte> bt)
                for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) for (var c = 0; c < 3; c++) result[(y * w + x) * 3 + c] = bt[0, c, y, x];
            else throw new InvalidOperationException("The model's output isn't a picture.");
            // outside the hole the original is kept exactly
            for (var p = 0; p < w * h; p++) if (!hole[p]) for (var c = 0; c < 3; c++) result[p * 3 + c] = img[p * 3 + c];
            return result;
        }
    }
}
