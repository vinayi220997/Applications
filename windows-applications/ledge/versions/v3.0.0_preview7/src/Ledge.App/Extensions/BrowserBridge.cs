using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Threading;
using Ledge.Core;
using Ledge.Sdk;

namespace Ledge.App.Extensions;

/// <summary>
/// Native messaging, both halves.
/// <para>The browser starts Ledge.exe with the extension's origin ("chrome-extension://id/") as its first argument;
/// <see cref="RunHost"/> then passes messages between the browser (stdin/stdout, 4-byte length + JSON) and the running
/// Ledge (a named pipe, one JSON message per line).</para>
/// <para>Inside Ledge, <see cref="BrowserBridge"/> listens on that pipe and hands each connection to the extension
/// channel whose browser-extension ids include the origin.</para>
/// </summary>
public static class BrowserBridge
{
    public const int MaxMessageBytes = 1024 * 1024;
    static readonly List<BrowserChannel> Channels = new();
    static CancellationTokenSource? _cts;

    /// <summary>The pipe for this Windows user and data folder (so a test copy never talks to the real one).</summary>
    public static string PipeName
    {
        get
        {
            var h = SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName + "|" + AppPaths.DataDir.TrimEnd('/', '\\').ToLowerInvariant()));
            return "ledge-browser-" + Convert.ToHexString(h)[..12].ToLowerInvariant();
        }
    }

    public static string HostsFolder => Path.Combine(AppPaths.DataDir, "native-hosts");

    internal static void Add(BrowserChannel c)
    {
        lock (Channels) Channels.Add(c);
        if (_cts == null) { _cts = new(); _ = Task.Run(() => ListenAsync(_cts.Token)); }
    }

    internal static void Remove(BrowserChannel c) { lock (Channels) Channels.Remove(c); }

    static async Task ListenAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(ct);
                var p = pipe; pipe = null;
                _ = Task.Run(() => ServeAsync(p, ct));
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Log.Error("browser bridge listen", ex); pipe?.Dispose(); await Task.Delay(1000, ct).ContinueWith(_ => { }); }
        }
    }

    static async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        BrowserPortImpl? port = null;
        try
        {
            var reader = new StreamReader(pipe, new UTF8Encoding(false));
            var hello = await reader.ReadLineAsync(ct);
            var origin = hello == null ? "" : JsonNode.Parse(hello)?["origin"]?.GetValue<string>() ?? "";
            var id = origin.Replace("chrome-extension://", "").Trim('/');
            BrowserChannel? channel;
            lock (Channels) channel = Channels.FirstOrDefault(c => c.ExtensionIds.Contains(id));
            if (channel == null) { Log.Info($"browser bridge: no extension handles {origin}"); return; }
            port = new BrowserPortImpl(pipe, origin);
            var p = port;
            Dispatcher.UIThread.Post(() => channel.OnConnected(p));
            while (!ct.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(ct);
                if (line == null) break;
                if (line.Length == 0) continue;
                port.Seen(line);
                Dispatcher.UIThread.Post(() => p.Raise(line));
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException) { }
        catch (Exception ex) { Log.Error("browser bridge connection", ex); }
        finally
        {
            pipe.Dispose();
            if (port != null) { var p = port; p.IsOpen = false; Dispatcher.UIThread.Post(p.RaiseClosed); }
        }
    }

    // ------------------------------------------------------------------ the native host process

    /// <summary>Runs as the native messaging host the browser started. Returns when the browser closes the connection.</summary>
    public static int RunHost(string origin)
    {
        var stdin = Console.OpenStandardInput();
        var stdout = Console.OpenStandardOutput();
        var outLock = new object();
        void ToBrowser(string json)
        {
            var b = Encoding.UTF8.GetBytes(json);
            if (b.Length > MaxMessageBytes) return;
            lock (outLock) { stdout.Write(BitConverter.GetBytes(b.Length)); stdout.Write(b); stdout.Flush(); }
        }

        NamedPipeClientStream? pipe = null;
        StreamWriter? writer = null;
        var gate = new object();
        var done = false;

        // pipe → browser, reconnecting while the browser keeps the host open
        var pump = new Thread(() =>
        {
            while (!done)
            {
                NamedPipeClientStream? p = null;
                try
                {
                    // Asynchronous (overlapped) is required on Windows: a synchronous pipe handle runs one read or write at a time,
                    // so the read below blocked every message from the browser (downloads never reached Ledge). Linux sockets don't.
                    p = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                    p.Connect(1500);
                    var w = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                    w.WriteLine(JsonSerializer.Serialize(new { origin }));
                    lock (gate) { pipe = p; writer = w; }
                    ToBrowser("{\"type\":\"ledge\",\"running\":true}");
                    var r = new StreamReader(p, new UTF8Encoding(false));
                    string? line;
                    while ((line = r.ReadLine()) != null) if (line.Length > 0) ToBrowser(line);
                }
                catch (Exception) { }
                lock (gate) { writer = null; pipe = null; }
                try { p?.Dispose(); } catch { }
                if (done) break;
                ToBrowser("{\"type\":\"ledge\",\"running\":false}");
                Thread.Sleep(2000);
            }
        }) { IsBackground = true };
        pump.Start();

        // browser → pipe
        var len = new byte[4];
        try
        {
            while (true)
            {
                if (!ReadExactly(stdin, len)) break;
                var n = BitConverter.ToInt32(len);
                if (n <= 0 || n > 64 * 1024 * 1024) break;
                var buf = new byte[n];
                if (!ReadExactly(stdin, buf)) break;
                string compact;
                try { compact = JsonNode.Parse(buf)?.ToJsonString() ?? ""; } catch { continue; }
                lock (gate) { try { writer?.WriteLine(compact); } catch { } }
            }
        }
        finally
        {
            done = true;
            lock (gate) { try { pipe?.Dispose(); } catch { } }
        }
        return 0;
    }

    static bool ReadExactly(Stream s, byte[] buf)
    {
        var read = 0;
        while (read < buf.Length)
        {
            var n = s.Read(buf, read, buf.Length - read);
            if (n <= 0) return false;
            read += n;
        }
        return true;
    }
}

sealed class BrowserPortImpl : IBrowserPort
{
    readonly Stream _pipe;
    readonly StreamWriter _writer;
    public BrowserPortImpl(Stream pipe, string origin)
    {
        _pipe = pipe; Origin = origin;
        _writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
    }
    public string Browser { get; private set; } = "Browser";
    public string Origin { get; }
    public bool IsOpen { get; set; } = true;
    public event Action<string>? Message;
    public event Action? Closed;

    /// <summary>Picks up the browser's name from a message that has "browser".</summary>
    public void Seen(string line)
    {
        if (Browser != "Browser" || !line.Contains("\"browser\"")) return;
        try { if (JsonNode.Parse(line)?["browser"]?.GetValue<string>() is { Length: > 0 and < 40 } b) Browser = b; } catch { }
    }

    public void Send(string json)
    {
        if (!IsOpen) return;
        string compact;
        try { compact = JsonNode.Parse(json)?.ToJsonString() ?? throw new ArgumentException("Not JSON"); }
        catch (JsonException) { throw new ArgumentException("Messages to the browser must be JSON."); }
        if (Encoding.UTF8.GetByteCount(compact) > BrowserBridge.MaxMessageBytes) throw new ArgumentException("Messages to the browser can be at most 1 MB.");
        try { lock (_writer) _writer.WriteLine(compact); }
        catch (Exception) { IsOpen = false; }
    }

    public void Raise(string line) { try { Message?.Invoke(line); } catch (Exception ex) { Log.Error("browser message handler", ex); } }
    public void RaiseClosed() { try { Closed?.Invoke(); } catch (Exception ex) { Log.Error("browser closed handler", ex); } }
}

/// <summary>One extension's native messaging host: registration with the browsers and its open connections.</summary>
sealed class BrowserChannel : IBrowserChannel
{
    readonly string _host, _description;
    readonly List<IBrowserPort> _ports = new();
    public IReadOnlyList<string> ExtensionIds { get; }
    public event Action<IBrowserPort>? Connected;

    static readonly (string Name, string RegKey, string LinuxDir)[] Browsers =
    {
        ("Chrome", @"Software\Google\Chrome\NativeMessagingHosts", "google-chrome"),
        ("Edge", @"Software\Microsoft\Edge\NativeMessagingHosts", "microsoft-edge"),
        ("Chromium", @"Software\Chromium\NativeMessagingHosts", "chromium"),
    };

    public BrowserChannel(string host, IReadOnlyList<string> ids, string description)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(host, @"^[a-z0-9_]+(\.[a-z0-9_]+)*$")) throw new ArgumentException("A native host name is lower case, like com.publisher.name.");
        _host = host; ExtensionIds = ids; _description = description;
        BrowserBridge.Add(this);
        // keep the registration pointing at this copy of Ledge (a portable Ledge may have moved)
        if (IsRegistered && !PointsHere()) try { Register(); } catch (Exception ex) { Log.Error("native host refresh", ex); }
    }

    public IReadOnlyList<IBrowserPort> Ports { get { lock (_ports) return _ports.Where(p => p.IsOpen).ToList(); } }

    internal void OnConnected(IBrowserPort p)
    {
        lock (_ports) { _ports.RemoveAll(x => !x.IsOpen); _ports.Add(p); }
        p.Closed += () => { lock (_ports) _ports.Remove(p); };
        Connected?.Invoke(p);
    }

    string ManifestPath => Path.Combine(BrowserBridge.HostsFolder, _host + ".json");

    /// <summary>What the browser should start: Ledge.exe, or on other systems a small script that runs Ledge.dll.</summary>
    static string HostCommand()
    {
        var exe = Environment.ProcessPath ?? "";
        if (OperatingSystem.IsWindows() && !Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) return exe;
        Directory.CreateDirectory(BrowserBridge.HostsFolder);
        if (OperatingSystem.IsWindows())
        {
            var cmd = Path.Combine(BrowserBridge.HostsFolder, "ledge-host.cmd");
            File.WriteAllText(cmd, $"@echo off\r\nset LEDGE_DATA_DIR={AppPaths.DataDir}\r\n\"{exe}\" \"{typeof(BrowserBridge).Assembly.Location}\" %*\r\n");
            return cmd;
        }
        var sh = Path.Combine(BrowserBridge.HostsFolder, "ledge-host.sh");
        var target = Path.GetFileNameWithoutExtension(exe) == "dotnet" ? $"\"{exe}\" \"{typeof(BrowserBridge).Assembly.Location}\"" : $"\"{exe}\"";
        File.WriteAllText(sh, $"#!/bin/sh\nexport LEDGE_DATA_DIR=\"{AppPaths.DataDir}\"\nexec {target} \"$@\"\n");
        File.SetUnixFileMode(sh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return sh;
    }

    bool PointsHere()
    {
        try { return JsonNode.Parse(File.ReadAllText(ManifestPath))?["path"]?.GetValue<string>() == HostCommand(); } catch { return false; }
    }

    public bool IsRegistered
    {
        get
        {
            if (!File.Exists(ManifestPath)) return false;
            if (!OperatingSystem.IsWindows()) return Browsers.Any(b => File.Exists(LinuxManifest(b.LinuxDir)));
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Browsers[0].RegKey + "\\" + _host);
            using var k2 = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Browsers[1].RegKey + "\\" + _host);
            return (k?.GetValue(null) as string) == ManifestPath || (k2?.GetValue(null) as string) == ManifestPath;
        }
    }

    string LinuxManifest(string dir) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", dir, "NativeMessagingHosts", _host + ".json");

    public string Register()
    {
        Directory.CreateDirectory(BrowserBridge.HostsFolder);
        var manifest = new JsonObject
        {
            ["name"] = _host, ["description"] = _description, ["path"] = HostCommand(), ["type"] = "stdio",
            ["allowed_origins"] = new JsonArray(ExtensionIds.Select(i => (JsonNode)$"chrome-extension://{i}/").ToArray()),
        };
        var text = manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(ManifestPath, text);
        var done = new List<string>();
        foreach (var b in Browsers)
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(b.RegKey + "\\" + _host);
                    k.SetValue(null, ManifestPath);
                }
                else
                {
                    var f = LinuxManifest(b.LinuxDir);
                    Directory.CreateDirectory(Path.GetDirectoryName(f)!);
                    File.WriteAllText(f, text);
                }
                done.Add(b.Name);
            }
            catch (Exception ex) { Log.Error("native host register " + b.Name, ex); }
        }
        return done.Count > 0 ? "Connected to " + string.Join(", ", done) + " for this Windows user." : "Couldn't register with any browser.";
    }

    public void Unregister()
    {
        foreach (var b in Browsers)
        {
            try
            {
                if (OperatingSystem.IsWindows()) Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(b.RegKey + "\\" + _host, throwOnMissingSubKey: false);
                else if (File.Exists(LinuxManifest(b.LinuxDir))) File.Delete(LinuxManifest(b.LinuxDir));
            }
            catch (Exception ex) { Log.Error("native host unregister " + b.Name, ex); }
        }
        try { File.Delete(ManifestPath); } catch { }
    }

    public void Dispose() => BrowserBridge.Remove(this);
}
