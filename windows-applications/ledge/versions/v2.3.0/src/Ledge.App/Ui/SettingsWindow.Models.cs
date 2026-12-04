using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ledge.App.Platform;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Settings › AI Models: this PC's hardware, which model each task uses, connections (cloud APIs, Ollama,
/// LM Studio), local model files and the list of every model found.</summary>
public sealed partial class SettingsWindow
{
    static AiModelStore M => AppHost.Models;

    string _modelSearch = "";
    int _modelCat;      // 0 = all, then ModelCategory + 1
    int _modelSrc;      // 0 = all, then ModelSource + 1
    StackPanel? _modelList;
    TextBlock? _modelCount;
    StackPanel? _taskPanel;
    readonly HashSet<string> _expandedModels = new();
    string? _editingConn;

    public static readonly string[] SourceNames = { "Cloud API", "Ollama", "LM Studio", "Local file" };

    Control AiModelsPage()
    {
        _modelList = new StackPanel { Spacing = 4 };
        _modelCount = U.Caption("");
        _taskPanel = new StackPanel { Spacing = 6 };
        var page = U.Col(6,
            U.Caption("Choose which model each AI feature in Ledge uses: a cloud service with your own key, a model running on this PC in Ollama or LM Studio, or an ONNX model file that Ledge runs itself. Only models that a connection lists or that Ledge has read from a file appear here. Nothing is downloaded or sent anywhere until you use a feature."),
            Header("This PC"),
            HardwareCard(),
            Header("Use for"),
            _taskPanel,
            Header("Connections"),
            ConnectionsPanel(),
            Header("Local model files"),
            LocalPanel(),
            Header("All models"),
            ModelFilters(),
            _modelCount,
            _modelList);
        RenderTasks();
        RenderModels();
        return page;
    }

    // ------------------------------------------------------------------ hardware

    Control HardwareCard()
    {
        var hw = HardwareDetector.Detect();
        var rows = U.Col(4);
        void Line(MaterialIconKind icon, string title, string value)
        {
            var t = new TextBlock { Text = value, FontSize = 13, TextWrapping = TextWrapping.Wrap };
            Avalonia.Automation.AutomationProperties.SetName(t, title);
            rows.Children.Add(U.Row(10, U.Icon(icon, 16), new TextBlock { Text = title, Width = 110, Opacity = 0.75, FontSize = 13 }, t));
        }
        Line(MaterialIconKind.Chip, "Processor", $"{hw.Cpu} ({hw.Threads} threads)");
        Line(MaterialIconKind.Memory, "Memory", HardwareInfo.Gb(hw.RamBytes));
        Line(MaterialIconKind.ExpansionCardVariant, "Graphics", hw.Gpus.Count == 0 ? "No graphics card found" : string.Join("\n", hw.Gpus.Select(g => g.Name + (g.DedicatedBytes > 0 ? $": {HardwareInfo.Gb(g.DedicatedBytes)} of its own memory" : ""))));
        Line(MaterialIconKind.Brain, "NPU", hw.Npus.Count == 0 ? "None found" : string.Join("\n", hw.Npus));
        var engines = OnnxEngine.Available
            ? $"ONNX Runtime {OnnxEngine.Version}: CPU" + (OnnxEngine.HasDirectML ? ", GPU through DirectML" : "")
            : "ONNX Runtime couldn't be loaded" + (OnnxEngine.LoadError is { } e ? ": " + e : "");
        Line(MaterialIconKind.Engine, "Ledge runs", engines);
        var dev = Choice(OnnxEngine.HasDirectML ? new[] { "Automatic (GPU if it works, else CPU)", "CPU only", "GPU (DirectML)" } : new[] { "Automatic (CPU here)", "CPU only" },
            Math.Min((int)M.Config.Device, OnnxEngine.HasDirectML ? 2 : 1), i => { M.Config.Device = (ComputeDevice)i; OnnxEngine.ForgetAll(); AppHost.SaveModels(); });
        Avalonia.Automation.AutomationProperties.SetName(dev, "Run ONNX models on");
        var note = hw.Npus.Count > 0
            ? "Your NPU was found. Ledge runs ONNX models on the GPU or CPU; the NPU is used by apps and runtimes that support it (for example Windows Studio Effects, or Ollama / LM Studio builds for your chip)."
            : "Models in Ollama and LM Studio use whatever those apps support on this PC.";
        return U.Card(U.Col(8, rows, U.Row(10, new TextBlock { Text = "Run ONNX models on", VerticalAlignment = VerticalAlignment.Center, FontSize = 13 }, dev), U.Caption(note)));
    }

    // ------------------------------------------------------------------ task defaults

    void RenderTasks()
    {
        if (_taskPanel == null) return;
        _taskPanel.Children.Clear();
        foreach (var task in Enum.GetValues<AiTask>())
        {
            var options = new List<(string Id, string Label)>();
            if (AiTasks.HasBuiltIn(task)) options.Add((AiTasks.BuiltIn, AiTasks.BuiltInName(task)));
            foreach (var m in M.Candidates(task).OrderBy(m => m.Source).ThenBy(m => m.Name))
                options.Add((m.Id, $"{m.DisplayName}  ·  {(m.ConnectionId != null ? M.Connection(m.ConnectionId)?.Name : "ONNX file")}"));
            var current = M.ModelFor(task)?.Id ?? (AiTasks.HasBuiltIn(task) ? AiTasks.BuiltIn : null);
            Control right;
            if (options.Count == 0)
                right = U.Caption(task == AiTask.Writing ? "No text model yet: add a connection below." : "None");
            else
            {
                var combo = new ComboBox { ItemsSource = options.Select(o => o.Label).ToList(), MinWidth = 320, MaxWidth = 460, PlaceholderText = "Choose a model" };
                combo.SelectedIndex = Math.Max(0, options.FindIndex(o => o.Id == current));
                if (current == null) combo.SelectedIndex = -1;
                Avalonia.Automation.AutomationProperties.SetName(combo, "Model for " + task);
                combo.SelectionChanged += (_, _) => U.Safe(() =>
                {
                    if (combo.SelectedIndex < 0) return;
                    M.SetDefault(task, options[combo.SelectedIndex].Id);
                    AppHost.SaveModels();
                });
                var test = U.BtnAsync("Test", () => TestTask(task), MaterialIconKind.PlayOutline);
                Avalonia.Automation.AutomationProperties.SetName(test, "Test " + task);
                right = U.Row(6, combo, test);
            }
            var desc = task switch
            {
                AiTask.Writing => "Text and Selected-text tools: rewrite, fix grammar, summarize, translate, your own instructions.",
                AiTask.SubjectDetection => "ONNX picture-to-mask models (U²-Net, ISNet, RMBG, BiRefNet and similar).",
                _ => "ONNX inpainting models (LaMa, MI-GAN and similar).",
            };
            var icon = U.Icon(task switch { AiTask.Writing => MaterialIconKind.CreationOutline, AiTask.SubjectDetection => MaterialIconKind.ImageFilterCenterFocus, _ => MaterialIconKind.Eraser }, 20);
            icon.Margin = new Thickness(0, 2, 16, 0); icon.VerticalAlignment = VerticalAlignment.Top;
            var text = U.Col(4, new TextBlock { Text = AiTasks.Title(task), FontSize = 14, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = desc, FontSize = 12, Opacity = 0.72, TextWrapping = TextWrapping.Wrap }, right);
            var dp = new DockPanel();
            DockPanel.SetDock(icon, Avalonia.Controls.Dock.Left);
            dp.Children.Add(icon); dp.Children.Add(text);
            _taskPanel.Children.Add(new Border { Background = CardBackground(0x14), CornerRadius = new CornerRadius(6), Padding = new Thickness(16, 10), Child = dp });
        }
    }

    /// <summary>Runs the task's model for real on a small sample and reports what happened.</summary>
    public async Task<string> TestTask(AiTask task)
    {
        string msg;
        var m = M.ModelFor(task);
        if (task == AiTask.Writing)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var reply = await AppHost.AiWriteAsync("Reply with exactly the word OK and nothing else.", "Connection test from Ledge.");
            msg = $"{m?.DisplayName} answered in {sw.Elapsed.TotalSeconds:0.0} s: \"{(reply.Length > 60 ? reply[..60] + "…" : reply)}\"";
        }
        else if (m == null) msg = "Using the built-in method (nothing to test).";
        else
        {
            using var sample = SampleImage();
            if (task == AiTask.SubjectDetection)
            {
                var info = await Task.Run(() => { OnnxEngine.Segment(m.Path!, m.Name, sample, 256, 256, M.Config.Device, out var i); return i; });
                msg = $"{m.Name} ran on {info.Device} in {info.Time.TotalMilliseconds:0} ms ({info.W}×{info.H}).";
            }
            else
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var model = await Task.Run(() => new OnnxEngine.InpaintModel(m.Path!, M.Config.Device));
                var mask = new SelectionMask(sample.Width, sample.Height);
                mask.Brush(new[] { new SkiaSharp.SKPoint(0.5f, 0.5f) }, 0.12f, 1, true);
                using var r = await Task.Run(() => Inpaint.Fill(sample, mask, model: model));
                msg = $"{m.Name} ran on {model.Device} in {sw.Elapsed.TotalMilliseconds:0} ms.";
            }
        }
        LastTestResult = msg;
        Toast.Show(msg, seconds: 6);
        return msg;
    }

    public string? LastTestResult { get; private set; }

    static SkiaSharp.SKBitmap SampleImage()
    {
        var b = new SkiaSharp.SKBitmap(256, 256);
        using var c = new SkiaSharp.SKCanvas(b);
        c.Clear(new SkiaSharp.SKColor(120, 170, 230));
        using var p = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(200, 60, 40), IsAntialias = true };
        c.DrawCircle(128, 128, 60, p);
        return b;
    }

    // ------------------------------------------------------------------ connections

    Control ConnectionsPanel()
    {
        var list = U.Col(6);
        foreach (var c in M.Config.Connections) list.Children.Add(ConnectionCard(c));
        if (M.Config.Connections.Count == 0) list.Children.Add(U.Caption("No connections yet."));
        var addCloud = U.Btn("Add cloud API", () => AddConnection(ConnectionKind.OpenAiCompatible), MaterialIconKind.CloudOutline);
        var addOllama = U.BtnAsync("Add Ollama", () => AddLocalServer(ConnectionKind.Ollama), MaterialIconKind.Server);
        var addLms = U.BtnAsync("Add LM Studio", () => AddLocalServer(ConnectionKind.LmStudio), MaterialIconKind.Server);
        list.Children.Add(U.Wrap(addCloud, addOllama, addLms));
        list.Children.Add(U.Caption("Cloud API works with any OpenAI-compatible service (OpenAI, Groq, Mistral, OpenRouter, Together, a company gateway…). Keys are encrypted for your Windows account and never shown, logged or copied."));
        return list;
    }

    public AiConnection AddConnection(ConnectionKind kind, string? url = null, string? name = null)
    {
        var c = new AiConnection
        {
            Kind = kind, BaseUrl = url ?? AiConnection.DefaultUrl(kind),
            Name = name ?? kind switch { ConnectionKind.Ollama => "Ollama", ConnectionKind.LmStudio => "LM Studio", _ => "Cloud API" },
        };
        M.Config.Connections.Add(c);
        AppHost.SaveModels();
        _editingConn = kind == ConnectionKind.OpenAiCompatible ? c.Id : null;
        Navigate("ai");
        return c;
    }

    async Task AddLocalServer(ConnectionKind kind)
    {
        var c = AddConnection(kind);
        await RefreshConnection(c);
    }

    /// <summary>Asks the connection for its models now.</summary>
    public async Task<int> RefreshConnection(AiConnection c)
    {
        try
        {
            var found = await new ModelDiscovery().ListAsync(c, AppHost.ConnectionKey(c));
            M.MergeConnectionModels(c, found);
            c.LastChecked = DateTime.Now; c.LastError = "";
            Toast.Show($"{c.Name}: {found.Count} model{(found.Count == 1 ? "" : "s")} found");
            return found.Count;
        }
        catch (Exception ex)
        {
            c.LastChecked = DateTime.Now; c.LastError = ex.Message;
            Toast.Show(ex.Message, error: true, seconds: 6);
            return -1;
        }
        finally
        {
            AppHost.SaveModels();
            if (_current == "ai") Navigate("ai");
        }
    }

    Control ConnectionCard(AiConnection c)
    {
        var count = M.Config.Models.Count(m => m.ConnectionId == c.Id);
        var status = c.LastError.Length > 0 ? "Problem: " + c.LastError
            : c.LastChecked is { } t ? $"{count} model{(count == 1 ? "" : "s")} · checked {Ago(t)}" : "Not checked yet";
        var kind = c.Kind switch { ConnectionKind.Ollama => "Ollama on " + c.ApiBase, ConnectionKind.LmStudio => "LM Studio on " + c.ApiBase, _ => "Cloud API · " + c.ApiBase };
        var on = Switch(c.Enabled, v => { c.Enabled = v; AppHost.SaveModels(); RenderTasks(); });
        Avalonia.Automation.AutomationProperties.SetName(on, "Use " + c.Name);
        var refresh = U.BtnAsync("Refresh models", async () => await RefreshConnection(c), MaterialIconKind.Refresh);
        Avalonia.Automation.AutomationProperties.SetName(refresh, "Refresh " + c.Name);
        var edit = U.Btn("Edit", () => { _editingConn = _editingConn == c.Id ? null : c.Id; Navigate("ai"); }, MaterialIconKind.PencilOutline);
        var remove = U.Btn("Remove", () =>
        {
            M.Config.Connections.Remove(c);
            M.Config.Models.RemoveAll(m => m.ConnectionId == c.Id);
            AppHost.SaveModels(); Navigate("ai");
            Toast.Show($"Removed {c.Name}" + (c.NeedsKey ? " and its key" : ""));
        }, MaterialIconKind.DeleteOutline);
        Avalonia.Automation.AutomationProperties.SetName(remove, "Remove " + c.Name);
        var body = U.Col(6,
            U.Row(10, U.Icon(c.Kind == ConnectionKind.OpenAiCompatible ? MaterialIconKind.CloudOutline : MaterialIconKind.Server, 20),
                U.Col(1, new TextBlock { Text = c.Name, FontSize = 14 }, new TextBlock { Text = kind, FontSize = 12, Opacity = 0.72 },
                    new TextBlock { Text = status, FontSize = 12, Opacity = c.LastError.Length > 0 ? 1 : 0.72, Foreground = c.LastError.Length > 0 ? Brushes.IndianRed : null, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 })),
            U.Wrap(on, refresh, edit, remove));
        if (_editingConn == c.Id)
        {
            var name = Field("Name", c.Name, v => { if (v.Length > 0) c.Name = v; AppHost.SaveModels(); }, width: 260);
            Avalonia.Automation.AutomationProperties.SetName(name, "Connection name");
            var url = Field(AiConnection.DefaultUrl(c.Kind), c.BaseUrl, v =>
            {
                if (!Uri.TryCreate(v, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) throw new FormatException("Enter a web address starting with http:// or https://");
                if (c.NeedsKey && u.Scheme == "http" && !u.IsLoopback) throw new FormatException("Use https:// so your key isn't sent unencrypted.");
                c.BaseUrl = v; AppHost.SaveModels();
            }, width: 320);
            Avalonia.Automation.AutomationProperties.SetName(url, "Connection address");
            body.Children.Add(Card(MaterialIconKind.TagOutline, "Name", "", name));
            body.Children.Add(Card(MaterialIconKind.Web, "Address", c.Kind == ConnectionKind.OpenAiCompatible ? "The API's base address, e.g. https://api.openai.com/v1" : "Where the server listens on this PC", url));
            if (c.NeedsKey)
            {
                var key = U.Input(string.IsNullOrEmpty(c.KeyProtected) ? "Paste your API key" : "Saved. Paste a new key to replace it.");
                key.PasswordChar = '•'; key.Width = 260;
                Avalonia.Automation.AutomationProperties.SetName(key, "API key");
                void SaveKey()
                {
                    if (string.IsNullOrWhiteSpace(key.Text)) return;
                    AppHost.SetConnectionKey(c, key.Text); key.Text = "";
                    AppHost.SaveModels(); Toast.Show("Key saved (encrypted)");
                    _ = RefreshConnection(c);
                }
                key.LostFocus += (_, _) => U.Safe(SaveKey);
                key.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) U.Safe(SaveKey); };
                body.Children.Add(Card(MaterialIconKind.KeyOutline, "API key", string.IsNullOrEmpty(c.KeyProtected) ? "No key saved" : "A key is saved (encrypted)", key));
            }
        }
        return new Border { Background = CardBackground(0x14), CornerRadius = new CornerRadius(6), Padding = new Thickness(16, 10), Child = body };
    }

    /// <summary>Saves a key for a connection (used by the Edit card and the self-test).</summary>
    public void SetKey(AiConnection c, string key) { AppHost.SetConnectionKey(c, key); AppHost.SaveModels(); }

    // ------------------------------------------------------------------ local files

    Control LocalPanel()
    {
        var folder = string.IsNullOrEmpty(M.Config.ModelsFolder) ? DefaultModelsFolder() : M.Config.ModelsFolder;
        var folderText = new TextBlock { Text = folder, FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
        Avalonia.Automation.AutomationProperties.SetName(folderText, "Models folder");
        var choose = U.BtnAsync("Choose…", async () => { if (await PickFolderAsync() is { } p) SetModelsFolder(p); }, MaterialIconKind.FolderOutline);
        var open = U.Btn("Open", () => { Directory.CreateDirectory(folder); AppHost.Platform.Open(folder); }, MaterialIconKind.FolderOpenOutline);
        var copy = Switch(M.Config.CopyOnImport, v => { M.Config.CopyOnImport = v; AppHost.SaveModels(); });
        Avalonia.Automation.AutomationProperties.SetName(copy, "Copy imported models");
        var import = U.BtnAsync("Import model files…", async () =>
        {
            var sp = StorageProvider;
            var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = true, Title = "Import models",
                FileTypeFilter = new[] { new FilePickerFileType("Models (GGUF, ONNX, Safetensors)") { Patterns = new[] { "*.gguf", "*.onnx", "*.safetensors" } } },
            });
            var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
            if (paths.Count > 0) await ImportModelFiles(paths);
        }, MaterialIconKind.FileImportOutline, accent: true);
        var scan = U.BtnAsync("Scan a folder…", async () => { if (await PickFolderAsync() is { } p) await ScanFolder(p, remember: true); }, MaterialIconKind.FolderSearchOutline);
        var col = U.Col(6,
            Card(MaterialIconKind.FolderOutline, "Models folder", "Where imported models are copied to (pick a drive with room, e.g. D:\\AI-Models)", U.Col(4, folderText, U.Row(6, choose, open))),
            Card(MaterialIconKind.ContentCopy, "Copy imported models into the models folder", "Off: Ledge remembers where each file is and leaves it there", copy),
            U.Wrap(import, scan));
        if (M.Config.ScanFolders.Count > 0)
        {
            var rows = U.Col(4);
            foreach (var f in M.Config.ScanFolders.ToList())
            {
                var rm = U.IconButton(MaterialIconKind.Close, "Stop scanning " + f, () => { M.Config.ScanFolders.Remove(f); AppHost.SaveModels(); Navigate("ai"); }, 14);
                Avalonia.Automation.AutomationProperties.SetName(rm, "Forget folder " + f);
                rows.Children.Add(U.Row(6, U.Icon(MaterialIconKind.FolderOutline, 14), new TextBlock { Text = f, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }, rm));
            }
            var again = U.BtnAsync("Scan these folders again", async () => { foreach (var f in M.Config.ScanFolders.ToList()) await ScanFolder(f, remember: false); }, MaterialIconKind.Refresh);
            col.Children.Add(U.Card(U.Col(6, U.Caption("Scanned folders"), rows, again)));
        }
        col.Children.Add(U.Caption("Ledge reads only each file's header (name, format, size, inputs and outputs). GGUF and Safetensors run in Ollama or LM Studio; ONNX models run inside Ledge. Python pickle files (.pt, .pth, .ckpt, .bin) are skipped because loading them can run code."));
        return col;
    }

    static string DefaultModelsFolder() => Path.Combine(AppPaths.DataDir, "models");

    async Task<string?> PickFolderAsync()
    {
        var r = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        return r.FirstOrDefault()?.TryGetLocalPath();
    }

    public void SetModelsFolder(string path)
    {
        Directory.CreateDirectory(path);
        M.Config.ModelsFolder = Path.GetFullPath(path);
        AppHost.SaveModels();
        Navigate("ai");
        Toast.Show("Models folder: " + M.Config.ModelsFolder);
    }

    /// <summary>Reads each file's header and adds it (copying it into the models folder when that's turned on).</summary>
    public async Task<int> ImportModelFiles(IEnumerable<string> paths)
    {
        var copyTo = M.Config.CopyOnImport ? (string.IsNullOrEmpty(M.Config.ModelsFolder) ? DefaultModelsFolder() : M.Config.ModelsFolder) : null;
        var errors = new List<string>(); var added = 0;
        foreach (var p in paths)
        {
            try
            {
                var m = await Task.Run(() =>
                {
                    var probe = LocalModels.Inspect(p);  // check it before copying anything
                    var src = probe.Format == "safetensors" && probe.Path != null && Directory.Exists(probe.Path) ? probe.Path : p;
                    if (copyTo == null) return probe;
                    var dest = LocalModels.CopyInto(copyTo, src);
                    return LocalModels.Inspect(Directory.Exists(dest) ? Directory.EnumerateFiles(dest, "*.safetensors").First() : dest);
                });
                M.AddOrUpdateFile(m); added++;
            }
            catch (Exception ex) { errors.Add($"{Path.GetFileName(p)}: {ex.Message}"); }
        }
        AppHost.SaveModels();
        Navigate("ai");
        Toast.Show(errors.Count == 0 ? $"Imported {added} model{(added == 1 ? "" : "s")}" : $"Imported {added}. Not imported: {string.Join("; ", errors)}", error: errors.Count > 0, seconds: errors.Count > 0 ? 8 : 3);
        return added;
    }

    public async Task<LocalModels.ScanResult> ScanFolder(string folder, bool remember)
    {
        var r = await Task.Run(() => LocalModels.Scan(folder));
        foreach (var m in r.Models) M.AddOrUpdateFile(m);
        if (remember && !M.Config.ScanFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) M.Config.ScanFolders.Add(folder);
        AppHost.SaveModels();
        Navigate("ai");
        var extra = new List<string>();
        if (r.SkippedUnsafe > 0) extra.Add($"{r.SkippedUnsafe} pickle file{(r.SkippedUnsafe == 1 ? "" : "s")} skipped");
        if (r.Failed.Count > 0) extra.Add($"{r.Failed.Count} unreadable");
        Toast.Show($"Found {r.Models.Count} model{(r.Models.Count == 1 ? "" : "s")} in {Path.GetFileName(folder.TrimEnd('/', '\\'))}" + (extra.Count > 0 ? " (" + string.Join(", ", extra) + ")" : ""), seconds: 5);
        return r;
    }

    // ------------------------------------------------------------------ model list

    Control ModelFilters()
    {
        var search = U.Input("Search models", _modelSearch);
        search.Width = 240;
        Avalonia.Automation.AutomationProperties.SetName(search, "Search models");
        search.TextChanged += (_, _) => { _modelSearch = search.Text ?? ""; RenderModels(); };
        var cats = new[] { "All categories" }.Concat(Enum.GetValues<ModelCategory>().Select(AiTasks.CategoryName)).ToArray();
        var cat = new ComboBox { ItemsSource = cats, SelectedIndex = _modelCat, MinWidth = 170 };
        Avalonia.Automation.AutomationProperties.SetName(cat, "Category");
        cat.SelectionChanged += (_, _) => { _modelCat = Math.Max(0, cat.SelectedIndex); RenderModels(); };
        var src = new ComboBox { ItemsSource = new[] { "All sources" }.Concat(SourceNames).ToArray(), SelectedIndex = _modelSrc, MinWidth = 140 };
        Avalonia.Automation.AutomationProperties.SetName(src, "Source");
        src.SelectionChanged += (_, _) => { _modelSrc = Math.Max(0, src.SelectedIndex); RenderModels(); };
        return U.Wrap(search, cat, src);
    }

    public IReadOnlyList<AiModel> FilteredModels() => M.Config.Models
        .Where(m => _modelCat == 0 || (int)m.Category == _modelCat - 1)
        .Where(m => _modelSrc == 0 || (int)m.Source == _modelSrc - 1)
        .Where(m => _modelSearch.Length == 0 || m.Name.Contains(_modelSearch, StringComparison.OrdinalIgnoreCase) || m.Format.Contains(_modelSearch, StringComparison.OrdinalIgnoreCase)
            || m.Details.Values.Any(v => v.Contains(_modelSearch, StringComparison.OrdinalIgnoreCase)))
        .OrderBy(m => m.Category).ThenBy(m => m.Name).ToList();

    void RenderModels()
    {
        if (_modelList == null) return;
        _modelList.Children.Clear();
        var list = FilteredModels();
        if (_modelCount != null) _modelCount.Text = M.Config.Models.Count == 0
            ? "No models yet. Add a connection or import model files above."
            : $"{list.Count} of {M.Config.Models.Count} models";
        foreach (var g in list.GroupBy(m => m.Category))
        {
            _modelList.Children.Add(new TextBlock { Text = AiTasks.CategoryName(g.Key), FontSize = 13, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
            foreach (var m in g.Take(200)) _modelList.Children.Add(ModelRow(m));
        }
    }

    Control ModelRow(AiModel m)
    {
        var source = m.ConnectionId != null ? M.Connection(m.ConnectionId)?.Name ?? SourceNames[(int)m.Source] : "Local " + m.Format.ToUpperInvariant();
        var bits = new List<string> { source };
        if (m.Format.Length > 0 && m.ConnectionId != null && m.Format != "API") bits.Add(m.Format.ToUpperInvariant());
        if (m.Details.TryGetValue("Parameters", out var pa)) bits.Add(pa);
        if (m.Details.TryGetValue("Quantization", out var q)) bits.Add(q);
        if (m.SizeBytes > 0) bits.Add(HardwareInfo.Gb(m.SizeBytes));
        var sub = new TextBlock { Text = string.Join("  ·  ", bits), FontSize = 12, Opacity = 0.72 };
        var note = new TextBlock { Text = m.Note, FontSize = 12, Opacity = m.Compatible ? 0.72 : 0.9, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 };
        var badge = new Border
        {
            CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(m.Compatible ? Color.FromArgb(0x40, 0x2E, 0x9E, 0x4F) : Color.FromArgb(0x40, 0xC0, 0x8A, 0x20)),
            Child = new TextBlock { Text = m.Compatible ? "Ready" : "Needs Ollama / LM Studio", FontSize = 11 },
        };
        var title = U.Row(8, new TextBlock { Text = m.DisplayName, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 380 }, badge);
        var on = Switch(m.Enabled, v => { m.Enabled = v; AppHost.SaveModels(); RenderTasks(); });
        Avalonia.Automation.AutomationProperties.SetName(on, "Enable " + m.Name);
        var expanded = _expandedModels.Contains(m.Id);
        var more = U.IconButton(expanded ? MaterialIconKind.ChevronUp : MaterialIconKind.ChevronDown, "Details", () => { if (!_expandedModels.Remove(m.Id)) _expandedModels.Add(m.Id); RenderModels(); }, 16);
        Avalonia.Automation.AutomationProperties.SetName(more, "Details " + m.Name);
        var body = U.Col(3, title, sub, note);
        if (expanded)
        {
            var det = U.Col(2);
            if (m.Capabilities.Count > 0) det.Children.Add(U.Caption("Can do: " + string.Join(", ", m.Capabilities)));
            foreach (var (k, v) in m.Details) det.Children.Add(U.Caption($"{k}: {v}"));
            if (m.Path != null) det.Children.Add(U.Caption("File: " + m.Path));
            var tasks = Enum.GetValues<AiTask>().Where(t => m.CanDo(t) || (m.Compatible && new AiModel { Category = m.Category, Source = m.Source, OnnxKind = m.OnnxKind, Enabled = true }.CanDo(t))).Select(t => AiTasks.Title(t)).ToList();
            det.Children.Add(U.Caption(tasks.Count > 0 ? "Can be chosen for: " + string.Join("; ", tasks) : "No Ledge feature uses this kind of model yet."));
            var actions = U.Wrap();
            if (m.Source == ModelSource.LocalFile)
            {
                if (m.Format is "gguf" or "safetensors")
                    foreach (var oc in M.Config.Connections.Where(c => c.Kind == ConnectionKind.Ollama))
                    {
                        var add = U.BtnAsync("Add to " + oc.Name, () => AddToOllama(m, oc), MaterialIconKind.Upload);
                        Avalonia.Automation.AutomationProperties.SetName(add, "Add to Ollama " + m.Name);
                        actions.Children.Add(add);
                    }
                if (m.Path != null) actions.Children.Add(U.Btn("Show in folder", () => AppHost.Platform.ShowInFolder(m.Path), MaterialIconKind.FolderOpenOutline));
                var rm = U.Btn("Remove from list", () =>
                {
                    M.Config.Models.Remove(m);
                    foreach (var k in M.Config.TaskDefaults.Where(kv => kv.Value == m.Id).Select(kv => kv.Key).ToList()) M.Config.TaskDefaults.Remove(k);
                    AppHost.SaveModels(); RenderModels(); RenderTasks();
                    Toast.Show("Removed from the list (the file wasn't deleted)");
                }, MaterialIconKind.Close);
                Avalonia.Automation.AutomationProperties.SetName(rm, "Remove model " + m.Name);
                actions.Children.Add(rm);
            }
            if (actions.Children.Count > 0) det.Children.Add(actions);
            body.Children.Add(det);
        }
        var row = new DockPanel();
        var icon = U.Icon(m.Category switch
        {
            ModelCategory.Text => MaterialIconKind.TextBoxOutline, ModelCategory.ImageGeneration => MaterialIconKind.ImagePlusOutline,
            ModelCategory.ImageEditing => MaterialIconKind.ImageEditOutline, ModelCategory.Audio => MaterialIconKind.Waveform,
            ModelCategory.Video => MaterialIconKind.VideoOutline, ModelCategory.Multimodal => MaterialIconKind.EyeOutline,
            ModelCategory.Embedding => MaterialIconKind.VectorPoint, _ => MaterialIconKind.CubeOutline,
        }, 20);
        icon.Margin = new Thickness(0, 2, 14, 0); icon.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(icon, Avalonia.Controls.Dock.Left);
        var right = U.Row(6, on, more); right.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(right, Avalonia.Controls.Dock.Right);
        row.Children.Add(icon); row.Children.Add(right); row.Children.Add(body);
        return new Border { Background = CardBackground(0x14), CornerRadius = new CornerRadius(6), Padding = new Thickness(16, 10), Child = row };
    }

    public async Task AddToOllama(AiModel m, AiConnection ollama)
    {
        var name = OllamaImporter.SafeName(m.Name);
        Toast.Show($"Sending {m.Name} to {ollama.Name}…", seconds: 10);
        var progress = new Progress<(string Step, double Fraction)>(p => Toast.Show($"{p.Step} ({p.Fraction:P0})", seconds: 10));
        await new OllamaImporter().ImportAsync(ollama.ApiBase, m, name, progress);
        Toast.Show($"{name} is now in {ollama.Name}");
        await RefreshConnection(ollama);
    }
}
